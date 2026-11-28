using Ardalis.Specification;
using Ardalis.Specification.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SpecificationEvaluator = Ardalis.Specification.EntityFrameworkCore.SpecificationEvaluator;

namespace VacancyCatalog.Dal.Repositories;

public class GenericRepository<T> : IGenericRepository<T> where T : class
{
    protected readonly CatalogDbContext Context;
    protected readonly DbSet<T> Set;

    public GenericRepository(CatalogDbContext context)
    {
        Context = context;
        Set = context.Set<T>();
    }

    public async Task<T?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        await Set.FindAsync([id], cancellationToken);

    public async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await Set.AsNoTracking().ToListAsync(cancellationToken);

    public async Task AddAsync(T entity, CancellationToken cancellationToken = default) =>
        await Set.AddAsync(entity, cancellationToken);

    public void Update(T entity) => Set.Update(entity);

    public void Delete(T entity) => Set.Remove(entity);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        Context.SaveChangesAsync(cancellationToken);

    // Specification pattern: репозиторій не знає, ЯКІ критерії, — лише застосовує їх до DbSet.
    // Будь-яка нова специфікація працює через той самий WithSpecification() без змін тут.

    public async Task<IReadOnlyList<T>> ListAsync(ISpecification<T> specification,
        CancellationToken cancellationToken = default) =>
        await Set.WithSpecification(specification).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TResult>> ListAsync<TResult>(ISpecification<T, TResult> specification,
        CancellationToken cancellationToken = default) =>
        await Set.WithSpecification(specification).ToListAsync(cancellationToken);

    public Task<int> CountAsync(ISpecification<T> specification, CancellationToken cancellationToken = default) =>
        SpecificationEvaluator.Default.GetQuery(Set, specification, evaluateCriteriaOnly: true)
            .CountAsync(cancellationToken);

    public Task<T?> FirstOrDefaultAsync(ISpecification<T> specification,
        CancellationToken cancellationToken = default) =>
        Set.WithSpecification(specification).FirstOrDefaultAsync(cancellationToken);
}
