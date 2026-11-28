using AutoMapper;
using Microsoft.Extensions.Logging;
using VacancyCatalog.Bll.Common;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Specifications;
using VacancyCatalog.Dal;
using VacancyCatalog.Domain.Entities;
using VacancyCatalog.Domain.Exceptions;

namespace VacancyCatalog.Bll.Services;

public interface IVacancyService
{
    Task<PagedResult<VacancyListItemDto>> GetListAsync(VacancyQuery query, CancellationToken cancellationToken);
    Task<VacancyDetailsDto> GetByIdAsync(long id, CancellationToken cancellationToken);
    Task<VacancyDetailsDto> CreateAsync(CreateVacancyDto input, CancellationToken cancellationToken);
    Task<VacancyDetailsDto> UpdateAsync(long id, UpdateVacancyDto input, CancellationToken cancellationToken);
    Task<VacancyDetailsDto> ChangeSalaryAsync(long id, ChangeSalaryDto input, CancellationToken cancellationToken);
    Task PublishAsync(long id, CancellationToken cancellationToken);
    Task CloseAsync(long id, CancellationToken cancellationToken);
    Task AddSkillAsync(long id, AddVacancySkillDto input, CancellationToken cancellationToken);
    Task RemoveSkillAsync(long id, long skillId, CancellationToken cancellationToken);
    Task DeleteAsync(long id, CancellationToken cancellationToken);
}

/// <summary>
/// Бізнес-операції з вакансіями. Сервіс не працює з EF напряму — лише через репозиторії й Unit of Work.
/// Правила самої сутності (зарплатна вилка, переходи стану, дубль навички) перевіряє сутність;
/// сервіс перевіряє правила, яким потрібні інші дані з БД (компанія існує, відділ належить їй, slug вільний).
/// SaveChangesAsync — один раз наприкінці кожної операції.
/// </summary>
public sealed class VacancyService(
    IUnitOfWork unitOfWork,
    IMapper mapper,
    TimeProvider timeProvider,
    ILogger<VacancyService> logger) : IVacancyService
{
    public async Task<PagedResult<VacancyListItemDto>> GetListAsync(VacancyQuery query,
        CancellationToken cancellationToken)
    {
        var spec = new VacancyFilterSpec(query);

        // Два запити до БД: COUNT(*) за тими самими критеріями і сама сторінка (OFFSET ... FETCH).
        var total = await unitOfWork.Vacancies.CountAsync(spec, cancellationToken);
        var items = await unitOfWork.Vacancies.ListAsync(spec, cancellationToken);

        return new PagedResult<VacancyListItemDto>(
            mapper.Map<List<VacancyListItemDto>>(items), total, query.Page, query.EffectivePageSize);
    }

    public async Task<VacancyDetailsDto> GetByIdAsync(long id, CancellationToken cancellationToken) =>
        mapper.Map<VacancyDetailsDto>(await LoadAsync(id, cancellationToken));

    public async Task<VacancyDetailsDto> CreateAsync(CreateVacancyDto input, CancellationToken cancellationToken)
    {
        await EnsureCompanyAndDepartmentAsync(input.CompanyId, input.DepartmentId, cancellationToken);
        await EnsureSkillsExistAsync(input.Skills.Select(s => s.SkillId).ToList(), cancellationToken);

        if (await unitOfWork.Vacancies.ExistsBySlugAsync(input.Slug, cancellationToken))
        {
            throw new ConflictException($"Vacancy with slug '{input.Slug}' already exists.", "slug_taken");
        }

        var vacancy = new Vacancy(input.CompanyId, input.DepartmentId, input.Title, input.Slug,
            input.SeniorityLevel, input.EmploymentType, input.WorkMode, input.City, input.Description);
        vacancy.ChangeSalary(input.SalaryMin, input.SalaryMax, input.Currency);
        foreach (var skill in input.Skills)
        {
            vacancy.AddSkill(skill.SkillId, skill.RequiredLevel, skill.IsMandatory);
        }

        await unitOfWork.Vacancies.AddAsync(vacancy, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken); // INSERT вакансії + її навичок — одна транзакція

        logger.LogInformation("Vacancy {VacancyId} ({Slug}) created for company {CompanyId}",
            vacancy.Id, vacancy.Slug, vacancy.CompanyId);
        return await GetByIdAsync(vacancy.Id, cancellationToken);
    }

    public async Task<VacancyDetailsDto> UpdateAsync(long id, UpdateVacancyDto input,
        CancellationToken cancellationToken)
    {
        var vacancy = await LoadAsync(id, cancellationToken);
        await EnsureCompanyAndDepartmentAsync(vacancy.CompanyId, input.DepartmentId, cancellationToken);

        vacancy.UpdateDetails(input.DepartmentId, input.Title, input.Description,
            input.SeniorityLevel, input.EmploymentType, input.WorkMode, input.City);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await GetByIdAsync(id, cancellationToken);
    }

    public async Task<VacancyDetailsDto> ChangeSalaryAsync(long id, ChangeSalaryDto input,
        CancellationToken cancellationToken)
    {
        var vacancy = await LoadAsync(id, cancellationToken);
        vacancy.ChangeSalary(input.SalaryMin, input.SalaryMax, input.Currency);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return mapper.Map<VacancyDetailsDto>(vacancy);
    }

    public async Task PublishAsync(long id, CancellationToken cancellationToken)
    {
        var vacancy = await LoadAsync(id, cancellationToken);
        vacancy.Publish(timeProvider.GetUtcNow().UtcDateTime);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Vacancy {VacancyId} published", id);
    }

    public async Task CloseAsync(long id, CancellationToken cancellationToken)
    {
        var vacancy = await LoadAsync(id, cancellationToken);
        vacancy.Close();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Vacancy {VacancyId} closed", id);
    }

    public async Task AddSkillAsync(long id, AddVacancySkillDto input, CancellationToken cancellationToken)
    {
        var vacancy = await LoadAsync(id, cancellationToken);
        await EnsureSkillsExistAsync([input.SkillId], cancellationToken);

        vacancy.AddSkill(input.SkillId, input.RequiredLevel, input.IsMandatory);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveSkillAsync(long id, long skillId, CancellationToken cancellationToken)
    {
        var vacancy = await LoadAsync(id, cancellationToken);
        vacancy.RemoveSkill(skillId);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken)
    {
        var vacancy = await unitOfWork.Vacancies.GetByIdAsync(id, cancellationToken)
            ?? throw new EntityNotFoundException(nameof(Vacancy), id);

        vacancy.MarkDeleted(); // м'яке видалення: UPDATE ... SET IsDeleted = 1
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Vacancy {VacancyId} deleted", id);
    }

    /// <summary>Вакансія з усім пов'язаним (eager loading, один запит) або 404.</summary>
    private async Task<Vacancy> LoadAsync(long id, CancellationToken cancellationToken) =>
        await unitOfWork.Vacancies.GetWithDetailsAsync(id, cancellationToken)
        ?? throw new EntityNotFoundException(nameof(Vacancy), id);

    private async Task EnsureCompanyAndDepartmentAsync(long companyId, long? departmentId,
        CancellationToken cancellationToken)
    {
        if (await unitOfWork.Companies.GetByIdAsync(companyId, cancellationToken) is null)
        {
            throw new ValidationException("CompanyId", $"Company {companyId} does not exist.");
        }

        if (departmentId is not null &&
            !await unitOfWork.Companies.HasDepartmentAsync(companyId, departmentId.Value, cancellationToken))
        {
            throw new ValidationException("DepartmentId",
                $"Department {departmentId} does not belong to company {companyId}.");
        }
    }

    private async Task EnsureSkillsExistAsync(IReadOnlyCollection<long> skillIds, CancellationToken cancellationToken)
    {
        if (skillIds.Count == 0)
        {
            return;
        }

        var found = await unitOfWork.Skills.ListAsync(new SkillsByIdsSpec(skillIds), cancellationToken);
        var missing = skillIds.Except(found.Select(s => s.Id)).ToList();
        if (missing.Count > 0)
        {
            throw new ValidationException("Skills", $"Unknown skill id(s): {string.Join(", ", missing)}.");
        }
    }
}
