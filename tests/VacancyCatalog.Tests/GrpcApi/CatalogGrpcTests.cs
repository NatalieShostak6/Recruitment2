using System.Net;
using System.Net.Http.Json;
using Grpc.Core;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VacancyCatalog.Api.Caching;
using VacancyCatalog.Api.GrpcServices;
using VacancyCatalog.Bll.Dtos;
using VacancyCatalog.Bll.Services;
using VacancyCatalog.Dal.Seeding;
using VacancyCatalog.Domain.Exceptions;
using VacancyCatalog.Grpc;
using VacancyCatalog.Tests.Support;
using Model = VacancyCatalog.Domain.Entities;

namespace VacancyCatalog.Tests.GrpcApi;

/// <summary>
/// gRPC-API каталогу через WebApplicationFactory: сервіси BLL — моки, але кешувальні декоратори, interceptor,
/// мапер винятків і middleware — справжні (як у Program.cs). Перевіряються мапінг у protobuf, статуси gRPC,
/// trailer x-cache (MISS → HIT-L1) та інвалідація кешу записом через REST.
/// </summary>
public sealed class CatalogGrpcTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Service = "catalog.CatalogService";

    private readonly Mock<IVacancyService> _vacancies = new();
    private readonly Mock<ISkillService> _skills = new();
    private readonly WebApplicationFactory<Program> _factory;

    public CatalogGrpcTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Remove(services.Single(d => d.ImplementationType == typeof(DatabaseInitializer)));
            services.AddScoped<IVacancyService>(provider =>
                ActivatorUtilities.CreateInstance<CachingVacancyService>(provider, _vacancies.Object));
            services.AddScoped<ISkillService>(provider =>
                ActivatorUtilities.CreateInstance<CachingSkillService>(provider, _skills.Object));
        }));
    }

    private GrpcTestClient Client() => GrpcTestClient.Create(_factory, Service);

    [Fact]
    public async Task GetVacancy_maps_the_card_and_the_second_call_is_served_from_memory()
    {
        _vacancies.Setup(s => s.GetByIdAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync(Card(42, "Senior .NET Developer"));
        var client = Client();

        var first = await client.CallAsync<GetVacancyRequest, Vacancy>("GetVacancy", new GetVacancyRequest { Id = 42 });
        var second = await client.CallAsync<GetVacancyRequest, Vacancy>("GetVacancy", new GetVacancyRequest { Id = 42 });

        Assert.Equal("vacancy=MISS", first.Cache);
        Assert.Equal("vacancy=HIT-L1", second.Cache);
        _vacancies.Verify(s => s.GetByIdAsync(42, It.IsAny<CancellationToken>()), Times.Once);

        var vacancy = second.Response;
        Assert.Equal("Senior .NET Developer", vacancy.Title);
        Assert.Equal("Softonix", vacancy.Company.Name);
        Assert.Null(vacancy.Department);
        Assert.Equal(SeniorityLevel.Senior, vacancy.Seniority);
        Assert.Equal(EmploymentType.FullTime, vacancy.EmploymentType);
        Assert.Equal(WorkMode.Remote, vacancy.WorkMode);
        Assert.Equal(Currency.Usd, vacancy.Currency);
        Assert.Equal(5200.50m, vacancy.SalaryMin.ToDecimal());
        Assert.Null(vacancy.SalaryMax);                       // не задано → поля немає (а не 0)
        Assert.True(vacancy.HasCity);
        Assert.False(vacancy.HasDescription);
        Assert.Equal(new DateTime(2026, 11, 20, 9, 0, 0, DateTimeKind.Utc), vacancy.PublishedAt.ToDateTime());
        var skill = Assert.Single(vacancy.Skills);
        Assert.Equal((SkillLevel.Advanced, SkillCategory.Technical, true),
            (skill.RequiredLevel, skill.Category, skill.IsMandatory));
    }

    [Fact]
    public async Task Missing_vacancy_returns_NotFound_and_is_not_cached()
    {
        _vacancies.Setup(s => s.GetByIdAsync(999, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException("Vacancy", 999));
        var client = Client();

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var error = await Assert.ThrowsAsync<RpcException>(() =>
                client.CallAsync<GetVacancyRequest, Vacancy>("GetVacancy", new GetVacancyRequest { Id = 999 }));
            Assert.Equal(StatusCode.NotFound, error.StatusCode);
            Assert.Equal("Vacancy with key '999' was not found.", error.Status.Detail);
        }

        _vacancies.Verify(s => s.GetByIdAsync(999, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task Non_positive_id_returns_InvalidArgument_without_touching_the_service(long id)
    {
        var error = await Assert.ThrowsAsync<RpcException>(() =>
            Client().CallAsync<GetVacancyRequest, Vacancy>("GetVacancy", new GetVacancyRequest { Id = id }));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        _vacancies.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Unexpected_error_returns_Internal_without_internal_details()
    {
        _vacancies.Setup(s => s.GetByIdAsync(1, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Login failed for user 'catalog_app'"));

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            Client().CallAsync<GetVacancyRequest, Vacancy>("GetVacancy", new GetVacancyRequest { Id = 1 }));

        Assert.Equal(StatusCode.Internal, error.StatusCode);
        Assert.Equal("An unexpected error occurred.", error.Status.Detail);
    }

    [Fact]
    public async Task Batch_returns_found_cards_and_missing_ids()
    {
        _vacancies.Setup(s => s.GetByIdAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(Card(7, "QA Engineer"));
        _vacancies.Setup(s => s.GetByIdAsync(8, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException("Vacancy", 8));
        var client = Client();

        var result = await client.CallAsync<GetVacanciesByIdsRequest, GetVacanciesByIdsResponse>("GetVacanciesByIds",
            new GetVacanciesByIdsRequest { Ids = { 7, 8, 7 } });

        Assert.Equal(7, Assert.Single(result.Response.Vacancies).Id);
        Assert.Equal([8L], result.Response.MissingIds);

        var tooMany = new GetVacanciesByIdsRequest { Ids = { Enumerable.Range(1, CatalogGrpcService.MaxBatchSize + 1).Select(i => (long)i) } };
        var error = await Assert.ThrowsAsync<RpcException>(() =>
            client.CallAsync<GetVacanciesByIdsRequest, GetVacanciesByIdsResponse>("GetVacanciesByIds", tooMany));
        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Fact]
    public async Task ListSkills_filters_by_optional_category()
    {
        _skills.Setup(s => s.GetAllAsync(It.IsAny<Model.SkillCategory?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Model.SkillCategory? category, CancellationToken _) =>
                [new SkillDto { Id = 3, Name = "Docker", Category = category ?? Model.SkillCategory.Tool }]);
        var client = Client();

        var all = await client.CallAsync<ListSkillsRequest, ListSkillsResponse>("ListSkills", new ListSkillsRequest());
        var tools = await client.CallAsync<ListSkillsRequest, ListSkillsResponse>("ListSkills",
            new ListSkillsRequest { Category = SkillCategory.Tool });
        var unspecified = await Assert.ThrowsAsync<RpcException>(() =>
            client.CallAsync<ListSkillsRequest, ListSkillsResponse>("ListSkills",
                new ListSkillsRequest { Category = SkillCategory.Unspecified }));

        Assert.Equal("Docker", Assert.Single(all.Response.Skills).Name);
        Assert.Equal(SkillCategory.Tool, Assert.Single(tools.Response.Skills).Category);
        Assert.Equal(StatusCode.InvalidArgument, unspecified.StatusCode);
        _skills.Verify(s => s.GetAllAsync(null, It.IsAny<CancellationToken>()), Times.Once);
        _skills.Verify(s => s.GetAllAsync(Model.SkillCategory.Tool, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Rest_update_invalidates_the_card_so_the_next_grpc_read_returns_fresh_data()
    {
        _vacancies.SetupSequence(s => s.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Card(5, "Middle .NET Developer"))
            .ReturnsAsync(Card(5, "Senior .NET Developer"));
        _vacancies.Setup(s => s.UpdateAsync(5, It.IsAny<UpdateVacancyDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Card(5, "Senior .NET Developer"));
        var grpc = Client();
        var http = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var before = await grpc.CallAsync<GetVacancyRequest, Vacancy>("GetVacancy", new GetVacancyRequest { Id = 5 });
        var cached = await grpc.CallAsync<GetVacancyRequest, Vacancy>("GetVacancy", new GetVacancyRequest { Id = 5 });
        var put = await http.PutAsJsonAsync("/api/vacancies/5", new
        {
            title = "Senior .NET Developer", seniorityLevel = "Senior", employmentType = "FullTime", workMode = "Remote",
        });
        var after = await grpc.CallAsync<GetVacancyRequest, Vacancy>("GetVacancy", new GetVacancyRequest { Id = 5 });

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(("vacancy=MISS", "vacancy=HIT-L1", "vacancy=MISS"), (before.Cache, cached.Cache, after.Cache));
        Assert.Equal(("Middle .NET Developer", "Senior .NET Developer"), (before.Response.Title, after.Response.Title));
    }

    [Fact]
    public async Task Correlation_id_from_grpc_metadata_is_echoed_back()
    {
        _vacancies.Setup(s => s.GetByIdAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync(Card(42, "Any"));

        var result = await Client().CallAsync<GetVacancyRequest, Vacancy>("GetVacancy", new GetVacancyRequest { Id = 42 },
            new Metadata { { "x-correlation-id", "lab06-grpc-check" } });

        Assert.Equal("lab06-grpc-check", result.Headers.GetValue("x-correlation-id"));
    }

    [Fact]
    public void Every_domain_enum_value_has_a_concrete_proto_counterpart()
    {
        AssertMapped<Model.SeniorityLevel, SeniorityLevel>();
        AssertMapped<Model.EmploymentType, EmploymentType>();
        AssertMapped<Model.WorkMode, WorkMode>();
        AssertMapped<Model.Currency, Currency>();
        AssertMapped<Model.SkillCategory, SkillCategory>();
        AssertMapped<Model.SkillLevel, SkillLevel>();

        foreach (var category in Enum.GetValues<Model.SkillCategory>())
        {
            Assert.Equal(category, CatalogGrpcMapping.ToDomain(CatalogGrpcMapping.ToProto<Model.SkillCategory, SkillCategory>(category)));
        }

        static void AssertMapped<TDomain, TProto>() where TDomain : struct, Enum where TProto : struct, Enum
        {
            foreach (var value in Enum.GetValues<TDomain>())
            {
                Assert.NotEqual(0, Convert.ToInt32(CatalogGrpcMapping.ToProto<TDomain, TProto>(value))); // не UNSPECIFIED
            }
        }
    }

    private static VacancyDetailsDto Card(long id, string title) => new()
    {
        Id = id,
        Title = title,
        Slug = $"vacancy-{id}",
        Company = new CompanySummaryDto { Id = 1, Name = "Softonix", Slug = "softonix", Industry = "IT" },
        SeniorityLevel = Model.SeniorityLevel.Senior,
        EmploymentType = Model.EmploymentType.FullTime,
        WorkMode = Model.WorkMode.Remote,
        City = "Lviv",
        SalaryMin = 5200.50m,
        Currency = Model.Currency.USD,
        IsOpen = true,
        PublishedAt = new DateTime(2026, 11, 20, 9, 0, 0), // з SQL Server — Kind = Unspecified, зберігається як UTC
        CreatedAt = new DateTime(2026, 11, 1),
        Skills =
        [
            new VacancySkillDto
            {
                SkillId = 1, SkillName = "C#", SkillCategory = Model.SkillCategory.Technical,
                RequiredLevel = Model.SkillLevel.Advanced, IsMandatory = true,
            },
        ],
    };
}
