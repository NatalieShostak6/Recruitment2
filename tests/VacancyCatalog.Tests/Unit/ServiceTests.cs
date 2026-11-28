using Ardalis.Specification;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Services;
using VacancyCatalog.Dal;
using VacancyCatalog.Dal.Repositories;
using VacancyCatalog.Domain.Entities;
using VacancyCatalog.Domain.Exceptions;
using VacancyCatalog.Tests.Support;

namespace VacancyCatalog.Tests.Unit;

/// <summary>Сервіси BLL з моками репозиторіїв і Unit of Work: бізнес-логіка без БД.</summary>
public class VacancyServiceTests
{
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<IVacancyRepository> _vacancies = new();
    private readonly Mock<ICompanyRepository> _companies = new();
    private readonly Mock<IGenericRepository<Skill>> _skills = new();
    private readonly VacancyService _service;

    public VacancyServiceTests()
    {
        _uow.SetupGet(u => u.Vacancies).Returns(_vacancies.Object);
        _uow.SetupGet(u => u.Companies).Returns(_companies.Object);
        _uow.SetupGet(u => u.Skills).Returns(_skills.Object);
        _service = new VacancyService(_uow.Object, TestMapper.Create(), TimeProvider.System,
            NullLogger<VacancyService>.Instance);
    }

    private static CreateVacancyDto Input() => new() { CompanyId = 1, Title = "Middle .NET", Slug = "middle-dotnet" };

    [Fact]
    public async Task Duplicate_slug_is_a_conflict_and_nothing_is_saved()
    {
        _companies.Setup(c => c.GetByIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(new Company("Acme", "acme"));
        _vacancies.Setup(v => v.ExistsBySlugAsync("middle-dotnet", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var error = await Assert.ThrowsAsync<ConflictException>(() => _service.CreateAsync(Input(), CancellationToken.None));

        Assert.Equal("slug_taken", error.ErrorCode);
        _vacancies.Verify(v => v.AddAsync(It.IsAny<Vacancy>(), It.IsAny<CancellationToken>()), Times.Never);
        _uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Unknown_company_is_a_validation_error()
    {
        var error = await Assert.ThrowsAsync<ValidationException>(() => _service.CreateAsync(Input(), CancellationToken.None));

        Assert.True(error.Errors.ContainsKey("CompanyId"));
    }

    [Fact]
    public async Task Unknown_skill_ids_are_reported()
    {
        _companies.Setup(c => c.GetByIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(new Company("Acme", "acme"));
        _skills.Setup(s => s.ListAsync(It.IsAny<ISpecification<Skill>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var input = new CreateVacancyDto { CompanyId = 1, Title = "T1t", Slug = "t1t", Skills = [new() { SkillId = 77 }] };
        var error = await Assert.ThrowsAsync<ValidationException>(() => _service.CreateAsync(input, CancellationToken.None));

        Assert.Contains("77", error.Errors["Skills"][0]);
    }

    [Fact]
    public async Task Missing_vacancy_is_not_found()
    {
        await Assert.ThrowsAsync<EntityNotFoundException>(() => _service.GetByIdAsync(404, CancellationToken.None));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => _service.PublishAsync(404, CancellationToken.None));
    }

    [Fact]
    public async Task Publish_changes_state_and_saves_once()
    {
        var vacancy = new Vacancy(1, null, "Dev", "dev");
        vacancy.AddSkill(1, SkillLevel.Basic);
        _vacancies.Setup(v => v.GetWithDetailsAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(vacancy);

        await _service.PublishAsync(5, CancellationToken.None);

        Assert.True(vacancy.IsOpen);
        _uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Paged_result_uses_database_count_not_page_size()
    {
        _vacancies.Setup(v => v.CountAsync(It.IsAny<ISpecification<Vacancy>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(8);
        _vacancies.Setup(v => v.ListAsync(It.IsAny<ISpecification<Vacancy>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var page = await _service.GetListAsync(new VacancyQuery { Page = 2, PageSize = 5 }, CancellationToken.None);

        Assert.Equal(8, page.TotalCount);
        Assert.Equal(2, page.TotalPages);
        Assert.False(page.HasNext);
        Assert.True(page.HasPrevious);
    }
}
