using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using Recruitment.ServiceDefaults.Caching;
using VacancyCatalog.Api.Caching;
using VacancyCatalog.Bll.Common;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Services;
using VacancyCatalog.Domain.Entities;
using VacancyCatalog.Domain.Exceptions;

namespace VacancyCatalog.Tests.Caching;

/// <summary>
/// Кешувальні декоратори так, як їх реєструє Program.cs (<c>AddCatalogCaching</c>), над моками BLL: скільки разів
/// запит дійшов до «бази» (моку), коли кеш інвалідується, а коли — ні. L2 — у пам'яті (Redis не налаштовано);
/// справжній Redis перевіряють тести платформи.
/// </summary>
public sealed class CatalogCachingTests : IDisposable
{
    private readonly Mock<IVacancyService> _vacancies = new();
    private readonly Mock<ISkillService> _skills = new();
    private readonly Mock<ICompanyService> _companies = new();
    private readonly IHost _host;

    public CatalogCachingTests()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            DisableDefaults = true,
            EnvironmentName = Environments.Development,
        });
        builder.Services.AddLogging();
        builder.Services.AddScoped(_ => _vacancies.Object); // «справжні» сервіси BLL, які обгортає декоратор
        builder.Services.AddScoped(_ => _skills.Object);
        builder.Services.AddScoped(_ => _companies.Object);
        builder.AddCatalogCaching();
        _host = builder.Build();

        _vacancies.Setup(s => s.GetByIdAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((long id, CancellationToken _) => new VacancyDetailsDto { Id = id, Title = $"Vacancy {id}" });
        _vacancies.Setup(s => s.GetListAsync(It.IsAny<VacancyQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((VacancyQuery q, CancellationToken _) => new PagedResult<VacancyListItemDto>([], 0, q.Page, q.EffectivePageSize));
    }

    public void Dispose() => _host.Dispose();

    /// <summary>Як новий HTTP-запит: новий scope, той самий кеш (singleton).</summary>
    private T Resolve<T>() where T : notnull => _host.Services.CreateScope().ServiceProvider.GetRequiredService<T>();

    private IVacancyService Vacancies => Resolve<IVacancyService>();

    private int CardLoads(long id) => _vacancies.Invocations.Count(i => i.Method.Name == "GetByIdAsync" && Equals(i.Arguments[0], id));

    private int ListLoads => _vacancies.Invocations.Count(i => i.Method.Name == "GetListAsync");

    [Fact]
    public async Task Decorators_wrap_the_registered_business_services()
    {
        Assert.IsType<CachingVacancyService>(Vacancies);
        Assert.IsType<CachingSkillService>(Resolve<ISkillService>());
        Assert.IsType<CachingCompanyService>(Resolve<ICompanyService>());

        await Vacancies.GetByIdAsync(1, CancellationToken.None);
        await Vacancies.GetByIdAsync(1, CancellationToken.None);
        await Vacancies.GetByIdAsync(2, CancellationToken.None);

        Assert.Equal((1, 1), (CardLoads(1), CardLoads(2))); // повторне читання — з кешу, не з бази
    }

    [Fact]
    public async Task Missing_vacancy_is_not_cached()
    {
        _vacancies.Setup(s => s.GetByIdAsync(404, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException("Vacancy", 404));

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Vacancies.GetByIdAsync(404, CancellationToken.None));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Vacancies.GetByIdAsync(404, CancellationToken.None));

        Assert.Equal(2, CardLoads(404));
    }

    [Fact]
    public async Task List_pages_are_cached_per_combination_of_query_parameters()
    {
        await Vacancies.GetListAsync(new VacancyQuery { WorkMode = WorkMode.Remote }, CancellationToken.None);
        await Vacancies.GetListAsync(new VacancyQuery { WorkMode = WorkMode.Remote }, CancellationToken.None);
        Assert.Equal(1, ListLoads);

        await Vacancies.GetListAsync(new VacancyQuery { WorkMode = WorkMode.Remote, Page = 2 }, CancellationToken.None);
        await Vacancies.GetListAsync(new VacancyQuery { WorkMode = WorkMode.Hybrid }, CancellationToken.None);
        await Vacancies.GetListAsync(new VacancyQuery { WorkMode = WorkMode.Remote, PageSize = 500 }, CancellationToken.None);
        await Vacancies.GetListAsync(new VacancyQuery { WorkMode = WorkMode.Remote, PageSize = 100 }, CancellationToken.None);

        Assert.Equal(4, ListLoads); // pageSize 500 і 100 — та сама сторінка (обмеження до 100), той самий ключ
    }

    public static TheoryData<string> Writes => new()
    {
        "Update", "ChangeSalary", "Publish", "Close", "AddSkill", "RemoveSkill", "Delete",
    };

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task Every_write_invalidates_the_card_and_all_list_pages(string write)
    {
        await Vacancies.GetByIdAsync(3, CancellationToken.None);
        await Vacancies.GetListAsync(new VacancyQuery(), CancellationToken.None);

        await RunWrite(Vacancies, write, 3);

        await Vacancies.GetByIdAsync(3, CancellationToken.None);
        await Vacancies.GetListAsync(new VacancyQuery(), CancellationToken.None);
        Assert.Equal((2, 2), (CardLoads(3), ListLoads));
    }

    [Fact]
    public async Task Creating_a_vacancy_invalidates_list_pages_only()
    {
        _vacancies.Setup(s => s.CreateAsync(It.IsAny<CreateVacancyDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VacancyDetailsDto { Id = 10 });
        await Vacancies.GetByIdAsync(3, CancellationToken.None);
        await Vacancies.GetListAsync(new VacancyQuery(), CancellationToken.None);

        await Vacancies.CreateAsync(new CreateVacancyDto(), CancellationToken.None);

        await Vacancies.GetByIdAsync(3, CancellationToken.None);
        await Vacancies.GetListAsync(new VacancyQuery(), CancellationToken.None);
        Assert.Equal((1, 2), (CardLoads(3), ListLoads));
    }

    [Fact]
    public async Task Rejected_write_keeps_the_cache_but_a_failure_after_save_clears_it()
    {
        _vacancies.Setup(s => s.PublishAsync(3, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DomainException("Vacancy is already open."));
        _vacancies.Setup(s => s.CloseAsync(3, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException("Connection lost after SaveChanges"));
        await Vacancies.GetByIdAsync(3, CancellationToken.None);

        await Assert.ThrowsAsync<DomainException>(() => Vacancies.PublishAsync(3, CancellationToken.None));
        await Vacancies.GetByIdAsync(3, CancellationToken.None);
        Assert.Equal(1, CardLoads(3)); // база не змінилась — кеш актуальний

        await Assert.ThrowsAsync<TimeoutException>(() => Vacancies.CloseAsync(3, CancellationToken.None));
        await Vacancies.GetByIdAsync(3, CancellationToken.None);
        Assert.Equal(2, CardLoads(3)); // невідомо, чи збережено, — безпечніше перечитати
    }

    [Fact]
    public async Task Skill_reference_is_cached_and_a_new_skill_refreshes_both_affected_lists()
    {
        _skills.Setup(s => s.GetAllAsync(It.IsAny<SkillCategory?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SkillDto { Id = 1, Name = "C#" }]);
        _skills.Setup(s => s.CreateAsync(It.IsAny<CreateSkillDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SkillDto { Id = 2, Name = "Kafka", Category = SkillCategory.Tool });
        var skills = Resolve<ISkillService>();

        foreach (var category in new SkillCategory?[] { null, SkillCategory.Tool, SkillCategory.Soft, null, SkillCategory.Tool })
        {
            await skills.GetAllAsync(category, CancellationToken.None);
        }

        await skills.CreateAsync(new CreateSkillDto { Name = "Kafka", Category = SkillCategory.Tool }, CancellationToken.None);
        foreach (var category in new SkillCategory?[] { null, SkillCategory.Tool, SkillCategory.Soft })
        {
            await skills.GetAllAsync(category, CancellationToken.None);
        }

        _skills.Verify(s => s.GetAllAsync(null, It.IsAny<CancellationToken>()), Times.Exactly(2));
        _skills.Verify(s => s.GetAllAsync(SkillCategory.Tool, It.IsAny<CancellationToken>()), Times.Exactly(2));
        _skills.Verify(s => s.GetAllAsync(SkillCategory.Soft, It.IsAny<CancellationToken>()), Times.Once); // не зачеплено
    }

    [Fact]
    public async Task Deleting_a_company_invalidates_cards_of_its_vacancies()
    {
        _companies.Setup(s => s.GetByIdAsync(1, true, It.IsAny<CancellationToken>())).ReturnsAsync(new CompanyDetailsDto
        {
            Id = 1, Vacancies = [new VacancyListItemDto { Id = 3 }, new VacancyListItemDto { Id = 4 }],
        });
        foreach (var id in new long[] { 3, 4, 5 })
        {
            await Vacancies.GetByIdAsync(id, CancellationToken.None);
        }

        await Resolve<ICompanyService>().DeleteAsync(1, CancellationToken.None);
        foreach (var id in new long[] { 3, 4, 5 })
        {
            await Vacancies.GetByIdAsync(id, CancellationToken.None);
        }

        Assert.Equal((2, 2, 1), (CardLoads(3), CardLoads(4), CardLoads(5)));
        _companies.Verify(s => s.DeleteAsync(1, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Cache_keys_follow_the_service_prefixed_schema()
    {
        await Vacancies.GetByIdAsync(42, CancellationToken.None);
        var cache = _host.Services.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>();

        Assert.True(cache.TryGetValue("catalog:vacancy:42", out _));
        Assert.Equal("catalog:skills:all", CatalogCache.Skills(null));
        Assert.Equal("catalog:skills:technical", CatalogCache.Skills(SkillCategory.Technical));
        Assert.Matches("^catalog:vacancies:[^:]+:[0-9a-f]{16}$", CatalogCache.VacancyList("v1", new VacancyQuery()));
        Assert.True(CatalogCache.VacancyPolicy.L1Ttl < CatalogCache.VacancyPolicy.L2Ttl);
    }

    private static Task RunWrite(IVacancyService service, string write, long id) => write switch
    {
        "Update" => service.UpdateAsync(id, new UpdateVacancyDto { Title = "New title" }, CancellationToken.None),
        "ChangeSalary" => service.ChangeSalaryAsync(id, new ChangeSalaryDto { SalaryMin = 1, SalaryMax = 2 }, CancellationToken.None),
        "Publish" => service.PublishAsync(id, CancellationToken.None),
        "Close" => service.CloseAsync(id, CancellationToken.None),
        "AddSkill" => service.AddSkillAsync(id, new AddVacancySkillDto { SkillId = 1 }, CancellationToken.None),
        "RemoveSkill" => service.RemoveSkillAsync(id, 1, CancellationToken.None),
        "Delete" => service.DeleteAsync(id, CancellationToken.None),
        _ => throw new ArgumentOutOfRangeException(nameof(write)),
    };
}
