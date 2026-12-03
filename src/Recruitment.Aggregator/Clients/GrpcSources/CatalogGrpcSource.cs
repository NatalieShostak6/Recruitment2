using Recruitment.Grpc.Common;
using VacancyCatalog.Grpc;

namespace Recruitment.Aggregator.Clients.GrpcSources;

/// <summary>vacancy-catalog-api через gRPC (catalog.proto): та сама <see cref="CatalogVacancy"/>, що й з REST.</summary>
public sealed class CatalogGrpcSource(CatalogService.CatalogServiceClient client, GrpcUnary grpc) : ICatalogSource
{
    public async Task<CatalogVacancy?> GetVacancyAsync(long id, CancellationToken cancellationToken) =>
        await grpc.CallAsync(options => client.GetVacancyAsync(new GetVacancyRequest { Id = id }, options),
            cancellationToken) is { } vacancy
            ? ToRecord(vacancy)
            : null;

    internal static CatalogVacancy ToRecord(Vacancy vacancy) => new(
        vacancy.Id,
        vacancy.Title,
        new CatalogCompany(vacancy.Company.Id, vacancy.Company.Name, vacancy.Company.Industry),
        vacancy.Department is { } department ? new CatalogDepartment(department.Id, department.Name) : null,
        ProtoEnum.Name(vacancy.Seniority) ?? "",
        ProtoEnum.Name(vacancy.EmploymentType) ?? "",
        ProtoEnum.Name(vacancy.WorkMode) ?? "",
        vacancy.HasCity ? vacancy.City : null,
        vacancy.SalaryMin?.ToDecimal(),
        vacancy.SalaryMax?.ToDecimal(),
        // CURRENCY_USD → Currency.Usd → "USD" (код ISO, як у REST).
        ProtoEnum.Name(vacancy.Currency)?.ToUpperInvariant() ?? "",
        vacancy.IsOpen,
        ProtoTime.ToDateTime(vacancy.PublishedAt),
        vacancy.Skills
            .Select(s => new CatalogVacancySkill(s.SkillId, s.SkillName, ProtoEnum.Name(s.RequiredLevel) ?? "", s.IsMandatory))
            .ToList());
}
