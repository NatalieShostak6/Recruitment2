using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Recruitment.Bll.Dtos;
using Recruitment.Bll.Services;
using Recruitment.Domain.Exceptions;

namespace Recruitment.Tests.Api;

/// <summary>
/// API-тести через WebApplicationFactory: сервіс BLL замінено моком, тож перевіряються саме
/// маршрутизація, валідація DTO, статуси й формат ProblemDetails (без БД).
/// </summary>
public class ApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly Mock<IApplicationService> _applications = new();

    public ApiTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped(_ => _applications.Object);
        }));
    }

    private HttpClient CreateClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost")
    });

    [Fact]
    public async Task Missing_application_returns_404_problem_details_with_trace_id()
    {
        _applications.Setup(s => s.GetByIdAsync(999, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("Application", 999));

        var response = await CreateClient().GetAsync("/api/applications/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(404, problem.GetProperty("status").GetInt32());
        Assert.True(problem.TryGetProperty("traceId", out _));
        Assert.True(problem.TryGetProperty("correlationId", out _));
    }

    [Fact]
    public async Task Repeated_hire_returns_409_conflict()
    {
        _applications.Setup(s => s.HireAsync(6, It.IsAny<HireDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BusinessConflictException("Transition \"Hired\" -> \"Hired\" is not allowed", "50002"));

        var response = await CreateClient().PostAsJsonAsync("/api/applications/6/hire", new HireDto());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("50002", problem.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Invalid_dto_returns_400_before_reaching_the_service()
    {
        var response = await CreateClient().PostAsJsonAsync("/api/applications/1/status", new { status = "Hired" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty("Status", out _));
        _applications.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Service_validation_exception_returns_400()
    {
        _applications.Setup(s => s.CreateAsync(It.IsAny<CreateApplicationDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ValidationException("CandidateId", "Candidate 5 does not exist."));

        var response = await CreateClient().PostAsJsonAsync("/api/applications", new { candidateId = 5, vacancyId = 1 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_returns_201_with_location()
    {
        _applications.Setup(s => s.CreateAsync(It.IsAny<CreateApplicationDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApplicationDetailsDto { Id = 42 });

        var response = await CreateClient().PostAsJsonAsync("/api/applications", new { candidateId = 1, vacancyId = 3 });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.EndsWith("/api/applications/42", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Change_status_returns_204()
    {
        _applications.Setup(s => s.ChangeStatusAsync(1, It.IsAny<ChangeStatusDto>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var response = await CreateClient().PostAsJsonAsync("/api/applications/1/status", new { status = "Screening" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Unexpected_exception_returns_500_without_internal_details()
    {
        _applications.Setup(s => s.GetByIdAsync(1, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Server=secret;Password=secret"));

        var response = await CreateClient().GetAsync("/api/applications/1");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("secret", body);
    }

    [Fact]
    public async Task Swagger_document_is_available()
    {
        var response = await CreateClient().GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/applications/{id}/hire", await response.Content.ReadAsStringAsync());
    }
}
