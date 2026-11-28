using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Bson.Serialization;
using TalentProfiles.Infrastructure.Persistence;

namespace TalentProfiles.Infrastructure.Seeding;

/// <summary>Наповнення однієї колекції початковими даними. Має бути ідемпотентним.</summary>
public interface IDataSeeder
{
    /// <summary>Порядок запуску: резюме раніше за нотатки, бо нотатки на них посилаються.</summary>
    int Order { get; }

    Task SeedAsync(CancellationToken ct = default);
}

/// <summary>
/// Базовий сідер: документи лежать у вбудованому Extended JSON (<c>Seeding/Data/*.json</c>) — ті самі, що й у
/// скрипті Лаб. 01, з тими самими ObjectId. Кожен документ десеріалізується в доменну сутність через BsonClassMap,
/// а потім вставляється одним bulk-викликом <c>InsertManyAsync</c>.
/// Ідемпотентність: якщо колекція вже не порожня (попередній запуск, скрипт Лаб. 01, реальні дані), сідер нічого не робить.
/// </summary>
internal abstract class JsonDataSeeder<TEntity>(IMongoCollection<TEntity> collection, ILogger logger) : IDataSeeder
{
    public abstract int Order { get; }

    protected abstract string ResourceName { get; }

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var collectionName = collection.CollectionNamespace.CollectionName;
        if (await collection.EstimatedDocumentCountAsync(cancellationToken: ct) > 0)
        {
            logger.LogInformation("Seeding skipped: collection {Collection} already has data", collectionName);
            return;
        }

        var documents = Load();
        await collection.InsertManyAsync(documents, cancellationToken: ct);
        logger.LogInformation("Seeded {Count} documents into {Collection}", documents.Count, collectionName);
    }

    internal IReadOnlyList<TEntity> Load()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var name = $"{typeof(JsonDataSeeder<>).Namespace}.Data.{ResourceName}";
        using var stream = assembly.GetManifestResourceStream(name)
                           ?? throw new InvalidOperationException($"Seed resource '{name}' not found.");
        using var reader = new StreamReader(stream);

        var array = BsonSerializer.Deserialize<BsonArray>(reader.ReadToEnd());
        return array.Select(d => BsonSerializer.Deserialize<TEntity>(d.AsBsonDocument)).ToList();
    }
}

internal sealed class ResumeSeeder(MongoDbContext context, ILogger<ResumeSeeder> logger)
    : JsonDataSeeder<Resume>(context.Resumes, logger)
{
    public override int Order => 1;
    protected override string ResourceName => "resumes.json";
}

internal sealed class InterviewNoteSeeder(MongoDbContext context, ILogger<InterviewNoteSeeder> logger)
    : JsonDataSeeder<InterviewNote>(context.InterviewNotes, logger)
{
    public override int Order => 2;
    protected override string ResourceName => "interviewNotes.json";
}

/// <summary>Запускає всі <see cref="IDataSeeder"/> під час старту — після <see cref="IndexCreationService"/>.</summary>
internal sealed class DataSeedingService(
    IServiceScopeFactory scopeFactory,
    IOptions<MongoDbOptions> options,
    ILogger<DataSeedingService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Seed)
        {
            logger.LogInformation("MongoDB seeding is disabled (MongoDb:Seed=false)");
            return;
        }

        using var scope = scopeFactory.CreateScope();
        foreach (var seeder in scope.ServiceProvider.GetServices<IDataSeeder>().OrderBy(s => s.Order))
        {
            await seeder.SeedAsync(cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
