using Testcontainers.MongoDb;

namespace TalentProfiles.Tests.Support;

/// <summary>
/// Справжній MongoDB 7 у Docker (Testcontainers) — та сама версія, що й у docker-compose Лаб. 01.
/// Один контейнер на всю колекцію тестів; кожен тест чи клас бере власну базу (<see cref="NewDatabaseName"/>),
/// тож тести не заважають одне одному.
/// </summary>
public sealed class MongoFixture : IAsyncLifetime
{
    private readonly MongoDbContainer _container = new MongoDbBuilder("mongo:7").Build();

    public string ConnectionString { get; private set; } = "";

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    public static string NewDatabaseName(string prefix = "tp") => $"{prefix}_{Guid.NewGuid():N}"[..30];

    /// <summary>Запуск скрипта Лаб. 01 у контейнері через mongosh (база talent_profiles).</summary>
    public async Task RunLab01ScriptAsync()
    {
        var script = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Lab01", "talent-profiles.mongodb.js"));
        await _container.CopyAsync(script, "/tmp/lab01.js");
        var result = await _container.ExecAsync(
            ["mongosh", "--quiet", "--username", MongoDbBuilder.DefaultUsername, "--password", MongoDbBuilder.DefaultPassword,
             "--authenticationDatabase", "admin", "/tmp/lab01.js"]);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Lab 01 script failed: {result.Stderr}");
        }
    }
}

[CollectionDefinition(Name)]
public sealed class MongoCollection : ICollectionFixture<MongoFixture>
{
    public const string Name = "mongo";
}
