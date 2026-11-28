using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Testcontainers.MsSql;
using VacancyCatalog.Dal;
using VacancyCatalog.Dal.Seeding;

namespace VacancyCatalog.Tests.Integration;

/// <summary>
/// Справжній SQL Server у Docker (Testcontainers). База створюється МІГРАЦІЯМИ (MigrateAsync) і наповнюється
/// тим самим сідером, що й застосунок. Один контейнер на всю колекцію тестів.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public string ServerConnectionString { get; private set; } = string.Empty;
    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        ServerConnectionString = _container.GetConnectionString();
        ConnectionString = DatabaseConnectionString("VacancyCatalogTests");

        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        await CatalogDataSeeder.SeedAsync(db, NullLogger.Instance);
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    public string DatabaseConnectionString(string database) =>
        new SqlConnectionStringBuilder(ServerConnectionString) { InitialCatalog = database }.ConnectionString;

    /// <summary>Новий контекст = як новий HTTP-запит. Лічильник фіксує кожну SQL-команду.</summary>
    public CatalogDbContext CreateContext(SqlCommandCounter? counter = null)
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>().UseSqlServer(ConnectionString);
        if (counter is not null)
        {
            options.AddInterceptors(counter);
        }

        return new CatalogDbContext(options.Options);
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}

/// <summary>Рахує SQL-команди, які EF Core надсилає на сервер (аналог перевірки «по логу SQL-запитів»).</summary>
public sealed class SqlCommandCounter : DbCommandInterceptor
{
    public List<string> Commands { get; } = [];

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Commands.Add(command.CommandText);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        Commands.Add(command.CommandText);
        return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Commands.Add(command.CommandText);
        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }
}
