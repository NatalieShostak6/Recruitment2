using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using VacancyCatalog.Dal.Repositories;
using VacancyCatalog.Domain.Entities;
using VacancyCatalog.Domain.Exceptions;

namespace VacancyCatalog.Dal;

/// <summary>
/// Unit of Work: усі репозиторії працюють з ОДНИМ <see cref="CatalogDbContext"/> і лише додають, змінюють
/// чи видаляють сутності в ньому. <see cref="SaveChangesAsync"/> викликається один раз наприкінці
/// бізнес-операції — EF Core записує всі зміни в одній транзакції.
/// (В eShop цю роль виконує сам DbContext: OrderingContext : IUnitOfWork.)
/// </summary>
public interface IUnitOfWork
{
    IVacancyRepository Vacancies { get; }
    ICompanyRepository Companies { get; }
    IVacancySkillRepository VacancySkills { get; }
    IGenericRepository<Skill> Skills { get; }
    IGenericRepository<Department> Departments { get; }

    /// <summary>
    /// Зберігає всі зміни. Помилки БД перекладаються на доменні винятки: порушення UNIQUE, FK/CHECK
    /// і конкурентне оновлення (ROWVERSION) → <see cref="ConflictException"/> (409).
    /// </summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed class UnitOfWork : IUnitOfWork
{
    private readonly CatalogDbContext _context;

    public UnitOfWork(CatalogDbContext context)
    {
        _context = context;
        Vacancies = new VacancyRepository(context);
        Companies = new CompanyRepository(context);
        VacancySkills = new VacancySkillRepository(context);
        Skills = new GenericRepository<Skill>(context);
        Departments = new GenericRepository<Department>(context);
    }

    public IVacancyRepository Vacancies { get; }
    public ICompanyRepository Companies { get; }
    public IVacancySkillRepository VacancySkills { get; }
    public IGenericRepository<Skill> Skills { get; }
    public IGenericRepository<Department> Departments { get; }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConflictException(
                "The record was changed by another request. Reload it and try again.", "concurrency_conflict", ex);
        }
        catch (DbUpdateException ex) when (Translate(ex) is { } translated)
        {
            throw translated;
        }
    }

    /// <summary>
    /// Захист від гонок: сервіс заздалегідь перевіряє унікальність, але два паралельні запити можуть
    /// обидва пройти перевірку — тоді спрацьовує UNIQUE-індекс БД, і клієнт усе одно отримує 409, а не 500.
    /// </summary>
    internal static ConflictException? Translate(DbUpdateException exception)
    {
        if (exception.InnerException is not SqlException sql)
        {
            return null;
        }

        return sql.Number switch
        {
            2601 or 2627 => new ConflictException(DuplicateMessage(sql.Message), "duplicate_key", exception),
            547 => new ConflictException(
                "The change violates a database constraint (foreign key or CHECK).", "constraint_violation", exception),
            _ => null
        };
    }

    private static string DuplicateMessage(string sqlMessage) => sqlMessage switch
    {
        _ when sqlMessage.Contains("UX_Vacancies_Slug") => "A vacancy with the same slug already exists.",
        _ when sqlMessage.Contains("UX_Companies_Slug") => "A company with the same slug already exists.",
        _ when sqlMessage.Contains("UX_Skills_Name") => "A skill with the same name already exists.",
        _ => "A record with the same unique value already exists."
    };
}
