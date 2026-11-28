using AutoMapper;
using Microsoft.Extensions.Logging;
using VacancyCatalog.Bll.Common;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Specifications;
using VacancyCatalog.Dal;
using VacancyCatalog.Domain.Entities;
using VacancyCatalog.Domain.Exceptions;

namespace VacancyCatalog.Bll.Services;

public interface ICompanyService
{
    Task<PagedResult<CompanyListItemDto>> GetListAsync(CompanyQuery query, CancellationToken cancellationToken);
    Task<CompanyDetailsDto> GetByIdAsync(long id, bool includeVacancies, CancellationToken cancellationToken);
    Task<CompanyDetailsDto> CreateAsync(CreateCompanyDto input, CancellationToken cancellationToken);
    Task DeleteAsync(long id, CancellationToken cancellationToken);
}

public sealed class CompanyService(
    IUnitOfWork unitOfWork,
    IMapper mapper,
    ILogger<CompanyService> logger) : ICompanyService
{
    public async Task<PagedResult<CompanyListItemDto>> GetListAsync(CompanyQuery query,
        CancellationToken cancellationToken)
    {
        var spec = new CompanyListSpec(query);
        var total = await unitOfWork.Companies.CountAsync(spec, cancellationToken);
        var items = await unitOfWork.Companies.ListAsync(spec, cancellationToken); // проєкція в DTO у SQL
        return new PagedResult<CompanyListItemDto>(items, total, query.Page, query.EffectivePageSize);
    }

    public async Task<CompanyDetailsDto> GetByIdAsync(long id, bool includeVacancies,
        CancellationToken cancellationToken)
    {
        // Explicit loading: без includeVacancies — 1 SQL-запит, з ним — 2.
        var company = await unitOfWork.Companies.GetWithVacanciesAsync(id, includeVacancies, cancellationToken)
            ?? throw new EntityNotFoundException(nameof(Company), id);

        var dto = mapper.Map<CompanyDetailsDto>(company);
        if (includeVacancies)
        {
            dto.Vacancies = mapper.Map<List<VacancyListItemDto>>(
                company.Vacancies.OrderByDescending(v => v.PublishedAt).ThenByDescending(v => v.Id));
        }

        return dto;
    }

    public async Task<CompanyDetailsDto> CreateAsync(CreateCompanyDto input, CancellationToken cancellationToken)
    {
        if (await unitOfWork.Companies.ExistsBySlugAsync(input.Slug, cancellationToken))
        {
            throw new ConflictException($"Company with slug '{input.Slug}' already exists.", "slug_taken");
        }

        var company = new Company(input.Name, input.Slug, input.Industry, input.WebsiteUrl);
        if (input.Profile is { } profile)
        {
            company.SetProfile(profile.About, profile.FoundedYear, profile.EmployeeCount, profile.LogoUrl);
        }

        foreach (var department in input.Departments)
        {
            company.AddDepartment(department.Name, department.CostCenter);
        }

        await unitOfWork.Companies.AddAsync(company, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken); // компанія + профіль + відділи — одна транзакція

        logger.LogInformation("Company {CompanyId} ({Slug}) created", company.Id, company.Slug);
        return mapper.Map<CompanyDetailsDto>(company);
    }

    public async Task DeleteAsync(long id, CancellationToken cancellationToken)
    {
        var company = await unitOfWork.Companies.GetForDeletionAsync(id, cancellationToken)
            ?? throw new EntityNotFoundException(nameof(Company), id);

        company.MarkDeleted(); // відкриті вакансії → DomainException → 409
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Company {CompanyId} deleted with {Vacancies} vacancies and {Departments} departments",
            id, company.Vacancies.Count, company.Departments.Count);
    }
}
