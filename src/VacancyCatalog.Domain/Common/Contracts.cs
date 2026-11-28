namespace VacancyCatalog.Domain.Common;

/// <summary>
/// Сутність з датами створення/зміни. CreatedAt ставить БД (DEFAULT SYSUTCDATETIME()),
/// UpdatedAt — DbContext при збереженні зміненої сутності.
/// </summary>
public interface IAuditable
{
    DateTime CreatedAt { get; }
    DateTime? UpdatedAt { get; }
}

/// <summary>
/// М'яке видалення: запис лишається в БД з IsDeleted = 1 і ховається глобальним фільтром запитів.
/// DbContext перетворює Remove() таких сутностей на UPDATE.
/// </summary>
public interface ISoftDeletable
{
    bool IsDeleted { get; }
    void MarkDeleted();
}
