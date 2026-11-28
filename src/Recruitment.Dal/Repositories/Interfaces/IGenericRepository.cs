namespace Recruitment.Dal.Repositories.Interfaces;

/// <summary>
/// Спільний CRUD для агрегатів. Методи повертають моделі, а не SqlDataReader / DataTable.
/// Конкретні інтерфейси додають лише специфічні запити (JOIN, виклик процедури).
/// </summary>
public interface IGenericRepository<T> where T : class
{
    Task<T?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Додає сутність і повертає її ключ.</summary>
    Task<long> AddAsync(T entity, CancellationToken cancellationToken = default);

    /// <summary>Видаляє (для таблиць з IsDeleted — м'яко). false — запис не знайдено.</summary>
    Task<bool> DeleteAsync(long id, CancellationToken cancellationToken = default);
}
