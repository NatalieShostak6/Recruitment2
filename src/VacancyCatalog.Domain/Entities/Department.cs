using VacancyCatalog.Domain.Common;

namespace VacancyCatalog.Domain.Entities;

/// <summary>Відділ компанії (таблиця Departments) — бік «багатьох» у зв'язку 1:N Company → Departments.</summary>
public class Department : IAuditable, ISoftDeletable
{
    public const int NameMaxLength = 100;
    public const int CostCenterMaxLength = 20;

    private Department() { } // для EF Core

    internal Department(Company company, string name, string? costCenter)
    {
        Company = company;
        CompanyId = company.Id;
        Rename(name, costCenter);
    }

    public long Id { get; private set; }
    public long CompanyId { get; private set; }
    public Company Company { get; private set; } = null!;
    public string Name { get; private set; } = string.Empty;
    public string? CostCenter { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public bool IsDeleted { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public void Rename(string name, string? costCenter)
    {
        Name = Guard.Text(name, nameof(Name), NameMaxLength);
        CostCenter = Guard.OptionalText(costCenter, nameof(CostCenter), CostCenterMaxLength);
    }

    public void MarkDeleted() => IsDeleted = true;
}
