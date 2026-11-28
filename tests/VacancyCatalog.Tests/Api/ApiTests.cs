using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VacancyCatalog.Bll.Common;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Services;
using VacancyCatalog.Dal.Seeding;
using VacancyCatalog.Domain.Exceptions;

namespace VacancyCatalog.Tests.Api;

/// <summary>
/// API-тести через WebApplicationFactory: сервіси BLL замінено моками, ініціалізатор БД вимкнено —
/// перевіряються маршрутизація, валідація (DataAnnotations + FluentValidation), статуси, ProblemDetails,
/// заголовки пагінації.
/// </summary>
public class ApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly Mock<IVacancyService> _vacancies = new();
    private readonly Mock<ICompanyService> _companies = new();

    public ApiTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var initializer = services.Single(d => d.ImplementationType == typeof(DatabaseInitializer));
            services.Remove(initializer);
            services.AddScoped(_ => _vacancies.Object);
            services.AddScoped(_ => _companies.Object);
        }));
    }

    private HttpClient CreateClient(WebApplicationFactory<Program>? factory = null) =>
        (factory ?? _factory).CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static object ValidVacancy => new
    {
        companyId = 1, title = "Middle .NET Developer", slug = "middle-dotnet", workMode = "Remote",
        salaryMin = 3000, salaryMax = 4000, skills = new[] { new { skillId = 1, requiredLevel = "Advanced" } }
    };

    [Fact]
    public async Task Create_returns_201_with_location()
    {
        _vacancies.Setup(s => s.CreateAsync(It.IsAny<CreateVacancyDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VacancyDetailsDto { Id = 42, Title = "Middle .NET Developer" });

        var response = await CreateClient().PostAsJsonAsync("/api/vacancies", ValidVacancy);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.EndsWith("/api/vacancies/42", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Empty_title_returns_400_with_field_errors_before_reaching_the_service()
    {
        var response = await CreateClient().PostAsJsonAsync("/api/vacancies", new { companyId = 1, title = "", slug = "ok-slug" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty("Title", out _));
        Assert.True(problem.TryGetProperty("traceId", out _));
        _vacancies.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task FluentValidation_errors_are_returned_as_validation_problem_details()
    {
        var response = await CreateClient().PostAsJsonAsync("/api/vacancies",
            new { companyId = 1, title = "Valid title", slug = "Not A Slug", salaryMin = 5000, salaryMax = 100 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        var errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("Slug", out _));
        Assert.True(errors.TryGetProperty("SalaryMin", out _));
        Assert.True(problem.TryGetProperty("correlationId", out _));
        _vacancies.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Numeric_enum_values_are_rejected()
    {
        var response = await CreateClient().PostAsJsonAsync("/api/vacancies",
            new { companyId = 1, title = "Valid title", slug = "ok-slug", workMode = 2 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Duplicate_slug_returns_409_with_error_code()
    {
        _vacancies.Setup(s => s.CreateAsync(It.IsAny<CreateVacancyDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConflictException("Vacancy with slug 'middle-dotnet' already exists.", "slug_taken"));

        var response = await CreateClient().PostAsJsonAsync("/api/vacancies", ValidVacancy);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("slug_taken", problem.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Domain_rule_violation_returns_409()
    {
        _vacancies.Setup(s => s.PublishAsync(1, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DomainException("Vacancy is already open."));

        var response = await CreateClient().PostAsync("/api/vacancies/1/publish", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Missing_vacancy_returns_404_problem_details()
    {
        _vacancies.Setup(s => s.GetByIdAsync(999, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException("Vacancy", 999));

        var response = await CreateClient().GetAsync("/api/vacancies/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(404, problem.GetProperty("status").GetInt32());
        Assert.Equal("GET /api/vacancies/999", problem.GetProperty("instance").GetString());
    }

    [Fact]
    public async Task Service_validation_exception_returns_400()
    {
        _vacancies.Setup(s => s.CreateAsync(It.IsAny<CreateVacancyDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ValidationException("CompanyId", "Company 99 does not exist."));

        var response = await CreateClient().PostAsJsonAsync("/api/vacancies", ValidVacancy);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Delete_returns_204()
    {
        _vacancies.Setup(s => s.DeleteAsync(3, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var response = await CreateClient().DeleteAsync("/api/vacancies/3");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task List_returns_page_metadata_in_body_and_headers()
    {
        _vacancies.Setup(s => s.GetListAsync(It.Is<VacancyQuery>(q => q.Page == 2 && q.PageSize == 5), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PagedResult<VacancyListItemDto>([new() { Id = 6 }, new() { Id = 7 }, new() { Id = 8 }], 13, 2, 5));

        var response = await CreateClient().GetAsync("/api/vacancies?page=2&pageSize=5&workMode=Remote");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("13", response.Headers.GetValues("X-Total-Count").Single());
        Assert.Equal("3", response.Headers.GetValues("X-Total-Pages").Single());
        var link = response.Headers.GetValues("Link").Single();
        Assert.Contains("rel=\"next\"", link);
        Assert.Contains("workMode=Remote", link);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(13, body.GetProperty("totalCount").GetInt32());
        Assert.True(body.GetProperty("hasNext").GetBoolean());
        Assert.Equal(3, body.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Invalid_query_returns_400()
    {
        var response = await CreateClient().GetAsync("/api/vacancies?page=0&sortBy=password");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.True(errors.TryGetProperty("Page", out _));
        Assert.True(errors.TryGetProperty("SortBy", out _));
    }

    [Fact]
    public async Task Company_without_open_vacancies_rule_returns_409_on_delete()
    {
        _companies.Setup(s => s.DeleteAsync(1, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DomainException("Company has open vacancies; close them before deleting the company."));

        var response = await CreateClient().DeleteAsync("/api/companies/1");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Unexpected_exception_returns_500_without_details_outside_development()
    {
        _vacancies.Setup(s => s.GetByIdAsync(1, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Server=secret;Password=secret"));

        var production = _factory.WithWebHostBuilder(b => b.UseEnvironment("Production"));
        var response = await CreateClient(production).GetAsync("/api/vacancies/1");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("secret", body);
    }

    [Fact]
    public async Task Swagger_document_lists_the_endpoints()
    {
        var json = await CreateClient().GetStringAsync("/swagger/v1/swagger.json");

        Assert.Contains("/api/vacancies/{id}/publish", json);
        Assert.Contains("/api/companies", json);
        Assert.Contains("/api/skills/{id}/vacancies", json);
    }
}
