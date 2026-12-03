using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Hiring.Grpc;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Recruitment.Aggregator.Aggregation;
using Recruitment.Grpc.Common;
using Recruitment.Platform.Tests.Grpc;
using Recruitment.Platform.Tests.Support;
using Recruitment.ServiceDefaults.Caching;
using TalentProfiles.Grpc;
using VacancyCatalog.Grpc;
using Application = Hiring.Grpc.Application;

namespace Recruitment.Platform.Tests.Aggregator;

/// <summary>
/// Справжній Aggregator (Program.cs, appsettings, DI) у пам'яті: gRPC-клієнти з AddGrpcClient, service discovery,
/// interceptor, retry policy і deadline каналу, обробники ServiceDefaults (X-Correlation-Id), кеш зібраних відповідей.
/// Замість мережі — <see cref="FakeHttpHandler"/>, що відповідає кадрами gRPC (<see cref="GrpcWire"/>).
/// </summary>
public sealed class AggregatorGrpcTests : IDisposable
{
    private const string Card = "/api/aggregator/applications/1/full";
    private const string GetVacancy = "/catalog.CatalogService/GetVacancy";

    private readonly FakeHttpHandler _upstream = new();
    private readonly List<WebApplicationFactory<RecruitmentAggregator>> _factories = [];
    private readonly List<GetInterviewStatsRequest> _statsRequests = [];

    public AggregatorGrpcTests() => _upstream
        .OnGrpc("/hiring.HiringService/GetApplication", GetApplicationRequest.Parser, r => r.Id == 1 ? HiringApplication() : null)
        .OnGrpc("/hiring.HiringService/GetCandidate", GetCandidateRequest.Parser, r => r.Id == 7 ? Candidate() : null)
        .OnGrpc("/hiring.HiringService/ListVacancyApplications", ListVacancyApplicationsRequest.Parser, r =>
            new ListVacancyApplicationsResponse
            {
                Items =
                {
                    Summary(1, 7, "Olena Kravets", ApplicationStatus.Interview, 9),
                    Summary(2, 8, "Andrii Bondar", ApplicationStatus.Rejected, 6),
                },
                TotalCount = 2,
            })
        .OnGrpc(GetVacancy, GetVacancyRequest.Parser, r => r.Id == 3 ? CatalogVacancy() : null, cache: "vacancy=HIT-L1")
        .OnGrpc("/talent.TalentProfilesService/ListApplicationInterviews", ListApplicationInterviewsRequest.Parser,
            r => new ListApplicationInterviewsResponse { Notes = { Note("n1", r.ApplicationId, 1, 8.5), Note("n2", r.ApplicationId, 2, 9) } },
            cache: "application-interviews=MISS")
        .OnGrpc("/talent.TalentProfilesService/GetResume", GetResumeRequest.Parser, r => r.Id == "r1" ? Resume() : null)
        .OnGrpc("/talent.TalentProfilesService/GetInterviewStats", GetInterviewStatsRequest.Parser, r =>
        {
            lock (_statsRequests)
            {
                _statsRequests.Add(r);
            }

            return new GetInterviewStatsResponse
            {
                // Сервер фільтрує сам: лише запитана вакансія.
                Stats = { new VacancyInterviewStats { VacancyId = r.VacancyId, Rounds = 2, AverageTotal = 8.75, Recommendations = { ["Hire"] = 2 } } },
            };
        });

    [Fact]
    public async Task Application_card_is_built_over_grpc_with_correlation_id_deadline_and_service_cache_status()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Card);
        request.Headers.Add("X-Correlation-Id", "lab06-grpc-test");

        var response = await CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var card = (await response.Content.ReadFromJsonAsync<ApplicationCardDto>(JsonSerializerOptions.Web))!;
        Assert.Empty(card.Warnings);
        Assert.All(card.Sources, s => Assert.Equal(("ok", "grpc"), (s.Status, s.Transport)));

        // trailer x-cache сервісу → sources[].cache
        Assert.Equal("vacancy=HIT-L1", card.Sources.Single(s => s.Service == "vacancy-catalog-api").Cache);
        Assert.Equal("application-interviews=MISS",
            card.Sources.Single(s => s.Resource == "interview notes of application 1").Cache);

        // proto → ті самі значення, що й через REST (enum — іменами .NET, гроші — decimal без втрат)
        Assert.Equal("Interview", card.Application.Status);
        Assert.Equal(["Applied", "Interview"], card.Application.History.Select(h => h.To));
        Assert.Equal("LinkedIn", card.Candidate!.Source);
        Assert.Equal(5200.50m, card.Candidate.ExpectedSalary);
        Assert.Equal(("Senior", "FullTime", "Hybrid"), (card.Vacancy!.Seniority, card.Vacancy.EmploymentType, card.Vacancy.WorkMode));
        Assert.Equal(new SalaryRangeDto(4500m, 6000.75m, "USD"), card.Vacancy.Salary);
        Assert.Equal("StrongHire", card.Interviews!.LatestRecommendation);
        Assert.Equal(["C#", "Docker"], card.SkillMatch!.Matched);

        // 5 gRPC-викликів, жодного REST; кожен несе X-Correlation-Id (метадані gRPC = заголовки HTTP/2) і deadline.
        Assert.Equal(5, _upstream.Requests.Count);
        Assert.All(_upstream.Requests, upstream =>
        {
            Assert.Contains("Service/", upstream.RequestUri!.AbsolutePath);
            Assert.Equal("lab06-grpc-test", Assert.Single(upstream.Headers.GetValues("X-Correlation-Id")));
            Assert.True(upstream.Headers.Contains("grpc-timeout"), "deadline is sent to the server");
        });
    }

    [Fact]
    public async Task Independent_grpc_calls_run_in_parallel()
    {
        // Каталог відповідає, лише коли Talent уже отримав запит, і навпаки: послідовні виклики не дочекалися б
        // одне одного (deadline), паралельні (Task.WhenAll) — проходять.
        var catalogStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var talentStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _upstream.On(GetVacancy, async (_, ct) =>
        {
            catalogStarted.TrySetResult();
            await talentStarted.Task.WaitAsync(TimeSpan.FromSeconds(4), ct);
            return GrpcWire.Ok(CatalogVacancy());
        });
        _upstream.On("/talent.TalentProfilesService/ListApplicationInterviews", async (_, ct) =>
        {
            talentStarted.TrySetResult();
            await catalogStarted.Task.WaitAsync(TimeSpan.FromSeconds(4), ct);
            return GrpcWire.Ok(new ListApplicationInterviewsResponse { Notes = { Note("n1", 1, 1, 8) } });
        });

        var card = await CreateClient().GetFromJsonAsync<ApplicationCardDto>(Card, JsonSerializerOptions.Web);

        Assert.All(card!.Sources, s => Assert.Equal("ok", s.Status));
    }

    [Fact]
    public async Task Not_found_status_means_missing_resource()
    {
        var response = await CreateClient().GetAsync("/api/aggregator/applications/42/full");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Single(_upstream.Requests); // NOT_FOUND не повторюється
    }

    [Fact]
    public async Task Unavailable_service_is_retried_once_then_gives_partial_response()
    {
        _upstream.On(GetVacancy, (_, _) => Task.FromResult(GrpcWire.Error(StatusCode.Unavailable, "catalog is down")));

        var card = await CreateClient().GetFromJsonAsync<ApplicationCardDto>(Card, JsonSerializerOptions.Web);

        Assert.Null(card!.Vacancy);
        Assert.NotNull(card.Candidate);
        Assert.NotNull(card.Interviews);
        Assert.Contains(card.Warnings, w => w.StartsWith("vacancy-catalog-api is unavailable", StringComparison.Ordinal));
        Assert.Contains(card.Sources, s => s is
            { Service: "vacancy-catalog-api", Status: "unavailable", Error: "gRPC Unavailable", Transport: "grpc" });
        // retry policy каналу: UNAVAILABLE — ще одна спроба
        Assert.Equal(2, _upstream.Requests.Count(r => r.RequestUri!.AbsolutePath == GetVacancy));
    }

    [Fact]
    public async Task Exceeded_deadline_is_reported_as_timeout()
    {
        _upstream.On(GetVacancy, async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct); // сервіс «завис»: канал скасує запит за deadline
            throw new InvalidOperationException("unreachable");
        });

        var card = await CreateClient(("Aggregator:GrpcDeadline", "00:00:01"))
            .GetFromJsonAsync<ApplicationCardDto>(Card, JsonSerializerOptions.Web);

        Assert.Contains(card!.Sources, s => s is { Service: "vacancy-catalog-api", Status: "unavailable", Error: "timeout" });
        Assert.Single(_upstream.Requests, r => r.RequestUri!.AbsolutePath == GetVacancy); // DEADLINE_EXCEEDED не повторюється
    }

    [Theory]
    [InlineData("true", "/api/applications/1")]                   // Development: REST-клієнти Лаб. 05
    [InlineData("false", "/hiring.HiringService/GetApplication")] // перемикання заборонене — заголовок ігнорується
    public async Task Transport_header_selects_rest_only_when_allowed(string allowOverride, string expectedPath)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Card);
        request.Headers.Add("X-Aggregator-Transport", "http");

        await CreateClient(("Aggregator:AllowTransportOverride", allowOverride)).SendAsync(request);

        Assert.Equal(expectedPath, _upstream.Requests.First().RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task Complete_response_is_cached_in_redis_and_no_cache_header_rebuilds_it()
    {
        var client = CreateClient();

        var first = await client.GetAsync(Card);
        Assert.Equal("aggregator-card=MISS", XCache(first));
        Assert.Equal(5, _upstream.Requests.Count);

        var second = await client.GetAsync(Card);
        Assert.Equal("aggregator-card=HIT-L2", XCache(second));
        Assert.Equal(5, _upstream.Requests.Count); // жодного виклику сервісів
        var cached = (await second.Content.ReadFromJsonAsync<ApplicationCardDto>(JsonSerializerOptions.Web))!;
        Assert.Equal("Senior .NET Developer", cached.Vacancy!.Title);

        using var fresh = new HttpRequestMessage(HttpMethod.Get, Card);
        fresh.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        var third = await client.SendAsync(fresh);
        Assert.Equal("aggregator-card=BYPASS", XCache(third));
        Assert.Equal(10, _upstream.Requests.Count);
    }

    [Fact]
    public async Task Partial_response_is_not_cached()
    {
        _upstream.On(GetVacancy, (_, _) => Task.FromResult(GrpcWire.Error(StatusCode.Unavailable, "catalog is down")));
        var client = CreateClient();

        Assert.Equal("aggregator-card=MISS", XCache(await client.GetAsync(Card)));
        Assert.Equal("aggregator-card=MISS", XCache(await client.GetAsync(Card))); // знову зібрано з сервісів
    }

    [Fact]
    public async Task Change_events_of_services_drop_aggregated_responses()
    {
        var client = CreateClient();
        var listener = _factories[^1].Services.GetRequiredService<ICacheInvalidationListener>();

        await client.GetAsync(Card);
        Assert.Equal("aggregator-card=HIT-L2", XCache(await client.GetAsync(Card)));

        // recruitment-api змінив заявку → картка зникла з Redis
        await listener.OnInvalidatedAsync(["hiring:application:1"], "recruitment-api: status changed", CancellationToken.None);
        Assert.Equal("aggregator-card=MISS", XCache(await client.GetAsync(Card)));

        // каталог змінив вакансію 3 → картка (за id заявки!) застаріла через версію вакансії
        await listener.OnInvalidatedAsync(["catalog:vacancy:3"], "vacancy-catalog-api: vacancy updated", CancellationToken.None);
        Assert.Equal("aggregator-card=HIT-L2, aggregator-card=STALE", XCache(await client.GetAsync(Card)));
        Assert.Equal("aggregator-card=HIT-L2", XCache(await client.GetAsync(Card)));

        // воронка: подія Hiring про заявки вакансії
        const string pipeline = "/api/aggregator/vacancies/3/pipeline";
        await client.GetAsync(pipeline);
        Assert.Equal("aggregator-pipeline=HIT-L2", XCache(await client.GetAsync(pipeline)));
        await listener.OnInvalidatedAsync(["hiring:vacancy:3:applications"], "recruitment-api: applied", CancellationToken.None);
        Assert.Equal("aggregator-pipeline=MISS", XCache(await client.GetAsync(pipeline)));
    }

    [Fact]
    public async Task Vacancy_pipeline_asks_talent_profiles_for_one_vacancy_only()
    {
        var pipeline = await CreateClient()
            .GetFromJsonAsync<VacancyPipelineDto>("/api/aggregator/vacancies/3/pipeline", JsonSerializerOptions.Web);

        Assert.Equal(2, pipeline!.Applications!.Total);
        Assert.Equal(2, pipeline.Interviews!.Rounds);
        Assert.All(pipeline.Sources, s => Assert.Equal("grpc", s.Transport));
        var stats = Assert.Single(_statsRequests);
        Assert.True(stats.HasVacancyId); // optional-поле задане: сервер поверне один рядок, а не всі вакансії
        Assert.Equal(3, stats.VacancyId);
    }

    [Fact]
    public async Task Renumbered_field_on_the_server_breaks_the_client_silently()
    {
        // Сервер зібрано з .proto, де в Vacancy "int64 id = 1" змінили на "int64 id = 100". Клієнт поля 100 не знає —
        // пропускає його без помилки, і Id стає 0 (значення за замовчуванням). Ламається не виклик, а дані.
        _upstream.On(GetVacancy, (_, _) => Task.FromResult(GrpcWire.Ok(ProtoCompatibilityTests.WithRenumberedId(CatalogVacancy()))));

        var card = await CreateClient().GetFromJsonAsync<ApplicationCardDto>(Card, JsonSerializerOptions.Web);

        Assert.Null(card!.Vacancy); // перевірка узгодженості агрегатора відкинула «чужу» вакансію
        Assert.Contains("vacancy-catalog-api returned vacancy 0 instead of 3; ignored.", card.Warnings);
    }

    [Theory]
    [InlineData("hiring:application:7", "hiring:application", 7L)]
    [InlineData("hiring:vacancy:3:applications", "hiring:vacancy", 3L)]
    [InlineData("talent:application:7:interviews", "talent:application", 7L)]
    [InlineData("talent:vacancy:3:interviews", "talent:vacancy", 3L)]
    [InlineData("catalog:vacancy:3", "catalog:vacancy", 3L)]
    [InlineData("catalog:vacancies:version", null, 0L)]
    [InlineData("catalog:skills:all", null, 0L)]
    [InlineData("aggregator:application:7:card", null, 0L)] // власні ключі — не цикл
    public void Upstream_keys_are_mapped_to_aggregated_entries(string key, string? kind, long id)
    {
        var mapped = AggregatedResponseInvalidation.Map(key);

        Assert.Equal(kind, mapped?.Kind);
        Assert.Equal(id, mapped?.Id ?? 0);
    }

    public void Dispose()
    {
        foreach (var factory in _factories)
        {
            factory.Dispose();
        }
    }

    private HttpClient CreateClient(params (string Key, string Value)[] settings)
    {
        var factory = new WebApplicationFactory<RecruitmentAggregator>().WithWebHostBuilder(builder =>
        {
            // Так Aspire передає адреси сервісів (WithReference): services__<ім'я>__<endpoint>__0.
            builder.UseSetting("services:recruitment-api:https:0", "https://hiring.test");
            builder.UseSetting("services:vacancy-catalog-api:https:0", "https://catalog.test");
            builder.UseSetting("services:talent-profiles-api:https:0", "https://talent.test");
            builder.UseSetting("Aggregator:GrpcDeadline", "00:00:05");
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }

            // Мережу замінює підставний обробник — для всіх клієнтів (gRPC і REST), решта конвеєра справжня.
            builder.ConfigureTestServices(services => services.ConfigureAll<HttpClientFactoryOptions>(options =>
                options.HttpMessageHandlerBuilderActions.Add(handlers => handlers.PrimaryHandler = _upstream)));
        });
        _factories.Add(factory);
        return factory.CreateClient();
    }

    private static string? XCache(HttpResponseMessage response) =>
        response.Headers.TryGetValues("X-Cache", out var values) ? string.Join(", ", values) : null;

    // ---------- відповіді сервісів (protobuf) ----------

    private static Timestamp Ago(int days) => Timestamp.FromDateTime(DateTime.UtcNow.AddDays(-days));

    private static Application HiringApplication() => new()
    {
        Id = 1, CandidateId = 7, VacancyId = 3, VacancyTitle = "Senior .NET Developer", CompanyName = "Softonix",
        Status = ApplicationStatus.Interview, Score = 9, AppliedAt = Ago(10),
        History =
        {
            new StageChange { ToStatus = ApplicationStatus.Applied, ChangedAt = Ago(10) },
            new StageChange { FromStatus = ApplicationStatus.Applied, ToStatus = ApplicationStatus.Interview, ChangedAt = Ago(5), ChangedBy = "hr" },
        },
    };

    private static Candidate Candidate() => new()
    {
        Id = 7, Email = "olena@example.com", FullName = "Olena Kravets", Source = CandidateSource.LinkedIn,
        Profile = new CandidateProfile
        {
            Headline = "Senior .NET", ExpectedSalary = DecimalValue.FromDecimal(5200.50m), Currency = "USD", NoticePeriodDays = 14,
        },
    };

    private static ApplicationSummary Summary(long applicationId, long candidateId, string name, ApplicationStatus status, int score) => new()
    {
        ApplicationId = applicationId, CandidateId = candidateId, CandidateName = name, VacancyId = 3, Status = status,
        Score = score, AppliedAt = Ago(3),
    };

    internal static Vacancy CatalogVacancy() => new()
    {
        Id = 3, Title = "Senior .NET Developer",
        Company = new Company { Id = 1, Name = "Softonix", Industry = "IT" },
        Seniority = SeniorityLevel.Senior, EmploymentType = EmploymentType.FullTime, WorkMode = WorkMode.Hybrid,
        City = "Lviv", SalaryMin = DecimalValue.FromDecimal(4500m), SalaryMax = DecimalValue.FromDecimal(6000.75m),
        Currency = Currency.Usd, IsOpen = true, PublishedAt = Ago(20),
        Skills =
        {
            new VacancySkill { SkillId = 1, SkillName = "C#", RequiredLevel = VacancyCatalog.Grpc.SkillLevel.Expert, IsMandatory = true },
            new VacancySkill { SkillId = 2, SkillName = "English B2+", RequiredLevel = VacancyCatalog.Grpc.SkillLevel.Advanced, IsMandatory = true },
            new VacancySkill { SkillId = 3, SkillName = "Docker", RequiredLevel = VacancyCatalog.Grpc.SkillLevel.Intermediate },
        },
    };

    private static InterviewNote Note(string id, long applicationId, int round, double total) => new()
    {
        Id = id, ApplicationId = applicationId, ResumeId = "r1", VacancyTitle = "Senior .NET Developer", Round = round,
        Stage = InterviewStage.Technical, InterviewerName = "Taras", TotalScore = total,
        Recommendation = round == 1 ? Recommendation.Hire : Recommendation.StrongHire, CreatedAt = Ago(round),
    };

    private static Resume Resume() => new()
    {
        Id = "r1", CandidateId = 7, CandidateFullName = "Olena Kravets", Headline = "Senior .NET Developer",
        Skills =
        {
            new ResumeSkill { Name = "c#", Years = 7, Level = TalentProfiles.Grpc.SkillLevel.Expert },
            new ResumeSkill { Name = "Docker", Years = 4 },
        },
        Tags = { "dotnet" },
    };
}
