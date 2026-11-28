using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace VacancyCatalog.Tests.Integration;

/// <summary>
/// Увесь застосунок проти справжнього SQL Server: на старті DatabaseInitializer застосовує міграції
/// й сідінг до окремої бази; далі — HTTP-запити, як на демонстрації.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class EndToEndApiTests(SqlServerFixture fixture)
{
    private WebApplicationFactory<Program> CreateFactory(string database) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:VacancyCatalogDb"] = fixture.DatabaseConnectionString(database),
                ["Database:ApplyMigrations"] = "true",
                ["Database:Seed"] = "true"
            })));

    private static HttpClient Client(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    [Fact]
    public async Task Create_get_conflict_and_paging_through_http()
    {
        await using var factory = CreateFactory("VacancyCatalogE2E");
        var client = Client(factory);

        var input = new
        {
            companyId = 1, departmentId = 1, title = "Middle .NET Developer", slug = "softonix-middle-dotnet",
            workMode = "Remote", salaryMin = 3000, salaryMax = 4000,
            skills = new[] { new { skillId = 1, requiredLevel = "Advanced" } }
        };

        var created = await client.PostAsJsonAsync("/api/vacancies", input);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var card = await client.GetFromJsonAsync<JsonElement>(created.Headers.Location);
        Assert.Equal("Softonix", card.GetProperty("company").GetProperty("name").GetString());
        Assert.Equal("Advanced", card.GetProperty("skills")[0].GetProperty("requiredLevel").GetString());

        var duplicate = await client.PostAsJsonAsync("/api/vacancies", input);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var page = await client.GetFromJsonAsync<JsonElement>("/api/vacancies?page=2&pageSize=5");
        Assert.Equal(9, page.GetProperty("totalCount").GetInt32()); // 8 seed + 1 створена
        Assert.Equal(4, page.GetProperty("items").GetArrayLength());

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"{created.Headers.Location}/publish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"{created.Headers.Location}/publish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/vacancies/999999")).StatusCode);
    }

    [Fact]
    public async Task Restarting_the_application_does_not_duplicate_seed_data()
    {
        for (var run = 0; run < 2; run++)
        {
            await using var factory = CreateFactory("VacancyCatalogRestart");
            var page = await Client(factory).GetFromJsonAsync<JsonElement>("/api/vacancies?pageSize=50");
            Assert.Equal(8, page.GetProperty("totalCount").GetInt32());
        }
    }
}
