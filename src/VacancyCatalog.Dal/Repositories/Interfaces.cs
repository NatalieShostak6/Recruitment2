using Ardalis.Specification;
using VacancyCatalog.Domain.Entities;
using VacancyCatalog.Domain.ReadModels;

namespace VacancyCatalog.Dal.Repositories;

/// <summary>
/// Async Generic Repository — той самий контракт, що в Лаб. 02, але реалізований на EF Core через DbSet&lt;T&gt;.
/// Методи, що звертаються до БД, асинхронні; Update/Delete лише змінюють стан сутності в контексті.
/// Складні вибірки передаються як специфікації (Specification pattern): репозиторій їх лише застосовує.
/// </summary>
public interface IGenericRepository<T> where T : class
{
    Task<T?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken = default);

    Task AddAsync(T entity, CancellationToken cancellationToken = default);

    void Update(T entity);

    void Delete(T entity);

    /// <summary>
    /// Частина контракту з Лаб. 02. Сервіси його не викликають: у бізнес-операції зберігає один раз
    /// <see cref="IUnitOfWork.SaveChangesAsync"/>.
    /// </summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>Вибірка за специфікацією (Where, Include, OrderBy, Skip/Take) — один SQL-запит.</summary>
    Task<IReadOnlyList<T>> ListAsync(ISpecification<T> specification, CancellationToken cancellationToken = default);

    /// <summary>Вибірка з проєкцією (Select у специфікації): SQL повертає лише потрібні колонки.</summary>
    Task<IReadOnlyList<TResult>> ListAsync<TResult>(ISpecification<T, TResult> specification,
        CancellationToken cancellationToken = default);

    /// <summary>Кількість рядків, що задовольняють критерії специфікації (без сортування й пагінації).</summary>
    Task<int> CountAsync(ISpecification<T> specification, CancellationToken cancellationToken = default);

    Task<T?> FirstOrDefaultAsync(ISpecification<T> specification, CancellationToken cancellationToken = default);
}

/// <summary>Вакансії. Специфічний запит — EAGER LOADING.</summary>
public interface IVacancyRepository : IGenericRepository<Vacancy>
{
    /// <summary>
    /// Картка вакансії з усім пов'язаним ОДНИМ запитом (Include/ThenInclude → JOIN):
    /// компанія з профілем, відділ, навички з довідника. Сутність відстежується — сервіс може її змінити.
    /// </summary>
    Task<Vacancy?> GetWithDetailsAsync(long id, CancellationToken cancellationToken = default);

    Task<bool> ExistsBySlugAsync(string slug, CancellationToken cancellationToken = default);
}

/// <summary>Компанії. Специфічний запит — EXPLICIT LOADING.</summary>
public interface ICompanyRepository : IGenericRepository<Company>
{
    /// <summary>
    /// 1-й запит — компанія (з профілем 1:1); 2-й запит — її вакансії, і лише коли
    /// <paramref name="includeVacancies"/> = true, тобто коли вони справді потрібні.
    /// </summary>
    Task<Company?> GetWithVacanciesAsync(long id, bool includeVacancies, CancellationToken cancellationToken = default);

    /// <summary>Компанія з явно довантаженими вакансіями й відділами — для м'якого видалення разом із ними.</summary>
    Task<Company?> GetForDeletionAsync(long id, CancellationToken cancellationToken = default);

    Task<bool> ExistsBySlugAsync(string slug, CancellationToken cancellationToken = default);

    Task<bool> HasDepartmentAsync(long companyId, long departmentId, CancellationToken cancellationToken = default);
}

/// <summary>Проміжна сутність M:N. Специфічний запит — LINQ to Entities через VacancySkill.</summary>
public interface IVacancySkillRepository : IGenericRepository<VacancySkill>
{
    /// <summary>
    /// «Які вакансії вимагають навичку»: фільтр за власними полями зв'язку (RequiredLevel, IsMandatory,
    /// AddedAt) і проєкція полів з обох боків M:N (Vacancy + Company, Skill) — один запит з JOIN.
    /// </summary>
    Task<IReadOnlyList<VacancySkillMatch>> FindVacanciesBySkillAsync(long skillId, SkillLevel? minLevel,
        bool mandatoryOnly, bool openOnly, DateTime? addedSince, CancellationToken cancellationToken = default);
}
