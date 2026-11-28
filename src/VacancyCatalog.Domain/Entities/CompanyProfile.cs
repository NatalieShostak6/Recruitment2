using VacancyCatalog.Domain.Common;
using VacancyCatalog.Domain.Exceptions;

namespace VacancyCatalog.Domain.Entities;

/// <summary>
/// Профіль компанії (таблиця CompanyProfiles) — зв'язок 1:1: первинний ключ CompanyId є водночас
/// зовнішнім ключем на Companies.
/// </summary>
public class CompanyProfile : IAuditable
{
    public const int AboutMaxLength = 2000;
    public const int LogoUrlMaxLength = 300;
    public const short MinFoundedYear = 1800;
    public const short MaxFoundedYear = 2100;

    private CompanyProfile() { } // для EF Core

    internal CompanyProfile(Company company)
    {
        Company = company;
        CompanyId = company.Id;
    }

    public long CompanyId { get; private set; }
    public Company Company { get; private set; } = null!;
    public string? About { get; private set; }
    public short? FoundedYear { get; private set; }
    public int? EmployeeCount { get; private set; }
    public string? LogoUrl { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Update(string? about, short? foundedYear, int? employeeCount, string? logoUrl)
    {
        if (foundedYear is < MinFoundedYear or > MaxFoundedYear)
        {
            throw new DomainException($"FoundedYear must be between {MinFoundedYear} and {MaxFoundedYear}.");
        }

        if (employeeCount is <= 0)
        {
            throw new DomainException("EmployeeCount must be positive.");
        }

        About = Guard.OptionalText(about, nameof(About), AboutMaxLength);
        FoundedYear = foundedYear;
        EmployeeCount = employeeCount;
        LogoUrl = Guard.OptionalText(logoUrl, nameof(LogoUrl), LogoUrlMaxLength);
    }
}
