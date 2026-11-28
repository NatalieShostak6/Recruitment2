using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TalentProfiles.Tests.Support;

/// <summary>
/// Справжній застосунок (Program.cs) у пам'яті, підключений до MongoDB з Testcontainers. На старті відпрацьовують
/// ті самі hosted services: колекції з JSON Schema, індекси, сідінг документами Лаб. 01.
/// </summary>
public sealed class TalentApiFactory(string connectionString, string database, bool initialize = true)
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("MongoDb:ConnectionString", connectionString);
        builder.UseSetting("MongoDb:DatabaseName", database);
        builder.UseSetting("MongoDb:InitializeDatabase", initialize.ToString());
        builder.UseSetting("MongoDb:Seed", initialize.ToString());
        builder.UseSetting("Serilog:MinimumLevel:Override:MongoDB.Command", "Warning");
    }
}
