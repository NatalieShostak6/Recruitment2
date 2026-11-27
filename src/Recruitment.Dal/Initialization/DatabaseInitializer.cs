using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Recruitment.Dal.Infrastructure;

namespace Recruitment.Dal.Initialization;

/// <summary>
/// Наповнює порожню базу (наприклад, контейнер SQL Server, піднятий Aspire) скриптами
/// Лаб. 01: schema.sql → procedures.sql → seed.sql. Скрипти ідемпотентні, тому повторний
/// запуск безпечний. Пакети розділяються рядками "GO" — так само, як це роблять SSMS/sqlcmd.
/// Вмикається лише налаштуванням Database:ApplyScripts=true (його задає AppHost).
/// </summary>
public sealed partial class DatabaseInitializer : IHostedService
{
    private static readonly string[] ScriptOrder = ["schema.sql", "procedures.sql", "seed.sql"];

    private readonly IConfiguration _configuration;
    private readonly DatabaseOptions _options;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(IConfiguration configuration, IOptions<DatabaseOptions> options,
        ILogger<DatabaseInitializer> logger)
    {
        _configuration = configuration;
        _options = options.Value;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_options.ApplyScripts)
        {
            return;
        }

        var connectionString = _configuration.GetConnectionString(DatabaseOptions.ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{DatabaseOptions.ConnectionStringName}' is not configured.");

        // Підключаємось до master: schema.sql сам створює HiringDb (IF DB_ID ... CREATE DATABASE) і робить USE.
        var builder = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" };

        var scriptsDirectory = Path.IsPathRooted(_options.ScriptsPath)
            ? _options.ScriptsPath
            : Path.Combine(AppContext.BaseDirectory, _options.ScriptsPath);

        await using var connection = await OpenWithRetryAsync(builder.ConnectionString, cancellationToken);

        foreach (var scriptName in ScriptOrder)
        {
            var path = Path.Combine(scriptsDirectory, scriptName);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"Database script '{scriptName}' was not found.", path);
            }

            var batches = SplitBatches(await File.ReadAllTextAsync(path, cancellationToken));
            _logger.LogInformation("Applying {Script}: {BatchCount} batches", scriptName, batches.Count);

            foreach (var batch in batches)
            {
                await using var command = new SqlCommand(batch, connection) { CommandTimeout = 120 };
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        _logger.LogInformation("HiringDb is initialized from Lab 01 scripts");
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Розділяє скрипт на пакети за рядками, що містять лише "GO".</summary>
    public static IReadOnlyList<string> SplitBatches(string script) =>
        GoSeparator().Split(script)
            .Where(batch => !string.IsNullOrWhiteSpace(batch))
            .ToList();

    private async Task<SqlConnection> OpenWithRetryAsync(string connectionString, CancellationToken cancellationToken)
    {
        const int maxAttempts = 10;
        for (var attempt = 1; ; attempt++)
        {
            var connection = new SqlConnection(connectionString);
            try
            {
                await connection.OpenAsync(cancellationToken);
                return connection;
            }
            catch (SqlException ex) when (attempt < maxAttempts)
            {
                await connection.DisposeAsync();
                _logger.LogWarning("SQL Server is not ready yet (attempt {Attempt}/{MaxAttempts}, error {SqlErrorNumber})",
                    attempt, maxAttempts, ex.Number);
                await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
            }
        }
    }

    [GeneratedRegex(@"^\s*GO\s*;?\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex GoSeparator();
}
