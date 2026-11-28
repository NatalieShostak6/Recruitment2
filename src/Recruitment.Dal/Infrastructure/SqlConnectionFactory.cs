using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Recruitment.Dal.Infrastructure;

/// <summary>Створює (але не відкриває) з'єднання з HiringDb.</summary>
public interface ISqlConnectionFactory
{
    SqlConnection Create();
}

public sealed class SqlConnectionFactory : ISqlConnectionFactory
{
    private readonly string _connectionString;

    public SqlConnectionFactory(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString(DatabaseOptions.ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Connection string '{DatabaseOptions.ConnectionStringName}' is not configured. " +
                $"Set ConnectionStrings:{DatabaseOptions.ConnectionStringName} in appsettings.json " +
                $"or the environment variable ConnectionStrings__{DatabaseOptions.ConnectionStringName}.");
    }

    public SqlConnection Create() => new(_connectionString);
}
