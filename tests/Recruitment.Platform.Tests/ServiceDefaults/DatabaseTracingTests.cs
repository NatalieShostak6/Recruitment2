using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenTelemetry.Trace;
using Testcontainers.MongoDb;
using Testcontainers.MsSql;

namespace Recruitment.Platform.Tests.ServiceDefaults;

/// <summary>
/// ServiceDefaults справді перетворює запити до БД на spans OpenTelemetry: SqlClient (Dapper/ADO.NET Лаб. 02 і
/// EF Core Лаб. 03) і вбудована інструментація драйвера MongoDB 3.x (Лаб. 04). Справжні SQL Server і MongoDB —
/// у контейнерах Testcontainers; spans збирає in-memory exporter замість OTLP.
/// </summary>
public sealed class DatabaseTracingTests : IAsyncLifetime
{
    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
    private readonly MongoDbContainer _mongo = new MongoDbBuilder("mongo:7").Build();

    public Task InitializeAsync() => Task.WhenAll(_sql.StartAsync(), _mongo.StartAsync());

    public async Task DisposeAsync()
    {
        await _sql.DisposeAsync();
        await _mongo.DisposeAsync();
    }

    [Fact]
    public async Task Sql_server_and_mongodb_commands_become_spans()
    {
        var exported = new List<Activity>();
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = Environments.Development,
            ApplicationName = "Recruitment.Platform.Tests",
        });
        builder.AddServiceDefaults();
        builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddInMemoryExporter(exported));

        using var host = builder.Build();
        await host.StartAsync();

        await using (var connection = new SqlConnection(_sql.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var command = new SqlCommand("SELECT COUNT(*) FROM sys.databases", connection);
            await command.ExecuteScalarAsync();
        }

        var mongo = new MongoClient(_mongo.GetConnectionString());
        await mongo.GetDatabase("lab05").GetCollection<BsonDocument>("probe").InsertOneAsync(new BsonDocument("x", 1));

        host.Services.GetRequiredService<TracerProvider>().ForceFlush();
        await host.StopAsync();

        var described = string.Join(", ", exported.Select(a => $"{a.Source.Name}:{a.DisplayName}"));
        Assert.True(exported.Any(IsSqlServerSpan), $"No SQL Server span. Exported: {described}");
        Assert.True(exported.Any(a => a.Source.Name == Extensions.MongoDbActivitySource
                                      && a.DisplayName.Contains("insert", StringComparison.OrdinalIgnoreCase)),
            $"No MongoDB insert span. Exported: {described}");
    }

    private static bool IsSqlServerSpan(Activity activity) =>
        activity.Tags.Any(tag => tag.Key is "db.system" or "db.system.name"
                                 && tag.Value is { } value
                                 && (value.Contains("mssql") || value.Contains("sql_server")));
}
