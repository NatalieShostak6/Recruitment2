using TalentProfiles.Domain.Common;

namespace TalentProfiles.Infrastructure.Persistence.Repositories;

/// <summary>
/// Спільна частина репозиторіїв: CRUD за <c>_id</c> і ОПТИМІСТИЧНА КОНКУРЕНТНІСТЬ через поле <c>version</c>.
/// Оновлення — це <c>ReplaceOne({ _id, version: очікувана }, документ з version + 1)</c>. Якщо хтось устиг
/// змінити документ, фільтр нічого не знайде (MatchedCount = 0) і зміна не перезапише чужу.
/// </summary>
internal abstract class MongoRepository<TEntity>(IMongoCollection<TEntity> collection) where TEntity : BaseEntity
{
    private const string IdField = "_id";
    private const string VersionField = "version";

    protected IMongoCollection<TEntity> Collection { get; } = collection;

    public async Task<TEntity?> GetByIdAsync(ObjectId id, CancellationToken ct = default) =>
        await Collection.Find(IdFilter(id)).FirstOrDefaultAsync(ct);

    public Task AddAsync(TEntity entity, CancellationToken ct = default) =>
        Collection.InsertOneAsync(entity, cancellationToken: ct);

    public async Task UpdateAsync(TEntity entity, CancellationToken ct = default)
    {
        var expectedVersion = entity.Version;
        entity.BumpVersion();

        var result = await Collection.ReplaceOneAsync(VersionFilter(entity.Id, expectedVersion), entity,
            cancellationToken: ct);

        if (result.MatchedCount == 0) // хтось змінив (або видалив) документ раніше
        {
            throw new ConflictException(
                $"{typeof(TEntity).Name} '{entity.Id}' was modified by another request " +
                $"(expected version {expectedVersion}). Reload it and retry.",
                ConflictException.VersionConflict);
        }
    }

    public async Task<bool> DeleteAsync(ObjectId id, int? expectedVersion, CancellationToken ct = default)
    {
        var filter = expectedVersion is null ? IdFilter(id) : VersionFilter(id, expectedVersion.Value);
        var result = await Collection.DeleteOneAsync(filter, ct);
        if (result.DeletedCount > 0)
        {
            return true;
        }

        // Нічого не видалено: документа немає (404) чи він має іншу версію (409)?
        if (expectedVersion is not null && await Collection.Find(IdFilter(id)).AnyAsync(ct))
        {
            throw new ConflictException(
                $"{typeof(TEntity).Name} '{id}' does not have version {expectedVersion}. Reload it and retry.",
                ConflictException.VersionConflict);
        }

        return false;
    }

    protected static FilterDefinition<TEntity> IdFilter(ObjectId id) => Builders<TEntity>.Filter.Eq(IdField, id);

    /// <summary>
    /// Документи, створені скриптом Лаб. 01, поля <c>version</c> не мають; для них очікувана версія — 0.
    /// </summary>
    private static FilterDefinition<TEntity> VersionFilter(ObjectId id, int expectedVersion)
    {
        var filter = Builders<TEntity>.Filter;
        var version = filter.Eq(VersionField, expectedVersion);
        if (expectedVersion == 0)
        {
            version |= filter.Exists(VersionField, false);
        }

        return IdFilter(id) & version;
    }
}
