using Microsoft.Extensions.Logging.Abstractions;
using Recruitment.Aggregator.Aggregation;
using Recruitment.Aggregator.Clients;
using Recruitment.Platform.Tests.Support;

namespace Recruitment.Platform.Tests.Aggregator;

/// <summary>
/// Aggregator без мережі: typed-клієнти працюють поверх підставних HttpMessageHandler-ів, що імітують три сервіси
/// (ті самі JSON-форми, що й справжні API Лаб. 02–04).
/// </summary>
public sealed class RecruitmentAggregatorTests
{
    private readonly FakeHttpHandler _hiring = new FakeHttpHandler()
        .Json("/api/applications/1", Application())
        .Json("/api/candidates/1", new
        {
            id = 1, email = "olena@example.com", fullName = "Olena Kravets", source = "LinkedIn",
            profile = new { headline = "Senior .NET", expectedSalary = 5200m, currency = "USD", readyToRelocate = false, noticePeriodDays = 14 },
        })
        .Json("/api/applications", new
        {
            items = new object[]
            {
                new { applicationId = 1, candidateId = 1, candidateName = "Olena Kravets", vacancyId = 1, status = "Interview", score = 9, appliedAt = DateTime.UtcNow },
                new { applicationId = 2, candidateId = 2, candidateName = "Andrii Bondar", vacancyId = 1, status = "Rejected", score = 6, appliedAt = DateTime.UtcNow },
            },
            page = 1, pageSize = 200, totalCount = 2,
        });

    private readonly FakeHttpHandler _catalog = new FakeHttpHandler().Json("/api/vacancies/1", Vacancy());

    private readonly FakeHttpHandler _talent = new FakeHttpHandler()
        .Json("/api/interview-notes", Notes(Note("n1", 1, 1, 8.6, "StrongHire"), Note("n2", 1, 2, 9, "Hire")))
        .Json("/api/resumes/r1", Resume(candidateId: 1))
        .Json("/api/interview-notes/stats/by-vacancy", new object[]
        {
            new { vacancyId = 1, vacancyTitle = "Senior .NET Developer", rounds = 2, averageTotal = 8.85, recommendations = new Dictionary<string, int> { ["Hire"] = 1, ["StrongHire"] = 1 } },
        });

    [Fact]
    public async Task Full_card_combines_all_three_services()
    {
        var card = await CreateAggregator().GetApplicationCardAsync(1, CancellationToken.None);

        Assert.NotNull(card);
        Assert.Empty(card.Warnings);
        Assert.All(card.Sources, s => Assert.Equal("ok", s.Status));
        Assert.Equal("Interview", card.Application.Status);
        Assert.Equal("olena@example.com", card.Candidate!.Email);   // recruitment-api
        Assert.Equal("r1", card.Candidate.ResumeId);                  // talent-profiles-api
        Assert.Equal("Softonix", card.Vacancy!.Company);              // vacancy-catalog-api
        Assert.Equal(2, card.Interviews!.Rounds);
        Assert.Equal(8.8, card.Interviews.AverageScore);
        Assert.Equal("Hire", card.Interviews.LatestRecommendation);

        // Вимоги каталогу проти навичок резюме (регістр не важливий): C# і Docker є, English B2+ (обов'язкова) — ні.
        Assert.Equal(["C#", "Docker"], card.SkillMatch!.Matched);
        Assert.Equal(["English B2+"], card.SkillMatch.MissingMandatory);
        Assert.Equal(67, card.SkillMatch.MatchPercent);
    }

    [Fact]
    public async Task Unavailable_talent_profiles_gives_partial_card_with_warning_instead_of_error()
    {
        _talent.Fail("/api/interview-notes", new HttpRequestException("Connection refused"));

        var card = await CreateAggregator().GetApplicationCardAsync(1, CancellationToken.None);

        Assert.NotNull(card);
        Assert.NotNull(card.Vacancy);      // інші сервіси відповіли
        Assert.NotNull(card.Candidate);
        Assert.Null(card.Interviews);      // секції немає (і в JSON її не буде)
        Assert.Null(card.SkillMatch);      // без резюме не обчислити
        var warning = Assert.Single(card.Warnings);
        Assert.StartsWith("talent-profiles-api is unavailable", warning);
        Assert.Contains(card.Sources, s => s is { Service: "talent-profiles-api", Status: "unavailable", Error: "connection failed" });
        Assert.Contains(card.Sources, s => s is { Resource: "resume", Status: "skipped" });
    }

    [Fact]
    public async Task Independent_calls_run_in_parallel()
    {
        // Кожен «сервіс» відповідає лише тоді, коли інший уже отримав запит. Послідовні виклики не дочекалися б
        // одне одного (5 с таймаут → unavailable), паралельні (Task.WhenAll) — проходять.
        var catalogStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var talentStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _catalog.On("/api/vacancies/1", async (_, ct) =>
        {
            catalogStarted.TrySetResult();
            await talentStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
            return FakeHttpHandler.JsonResponse(Vacancy());
        });
        _talent.On("/api/interview-notes", async (_, ct) =>
        {
            talentStarted.TrySetResult();
            await catalogStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
            return FakeHttpHandler.JsonResponse(Notes(Note("n1", 1, 1, 8, "Hire")));
        });

        var card = await CreateAggregator().GetApplicationCardAsync(1, CancellationToken.None);

        Assert.All(card!.Sources, s => Assert.Equal("ok", s.Status));
    }

    [Fact]
    public async Task Missing_application_returns_null_and_unavailable_hiring_throws()
    {
        Assert.Null(await CreateAggregator().GetApplicationCardAsync(42, CancellationToken.None));

        _hiring.Fail("/api/applications/1", new HttpRequestException("Connection refused"));
        var exception = await Assert.ThrowsAsync<UpstreamUnavailableException>(
            () => CreateAggregator().GetApplicationCardAsync(1, CancellationToken.None));
        Assert.Equal("recruitment-api", exception.Service);
    }

    [Fact]
    public async Task Data_of_other_applications_and_candidates_is_dropped_with_warnings()
    {
        _talent.Json("/api/interview-notes", Notes(Note("n1", 1, 1, 8, "Hire"), Note("n9", 99, 1, 3, "NoHire")))
            .Json("/api/resumes/r1", Resume(candidateId: 5));

        var card = await CreateAggregator().GetApplicationCardAsync(1, CancellationToken.None);

        Assert.Equal(["n1"], card!.Interviews!.Notes.Select(n => n.Id));
        Assert.Null(card.Candidate!.ResumeId);
        Assert.Contains(card.Warnings, w => w.Contains("other applications"));
        Assert.Contains(card.Warnings, w => w.Contains("belongs to candidate 5"));
    }

    [Fact]
    public async Task Client_cancellation_stops_outgoing_calls_instead_of_becoming_a_warning()
    {
        using var cts = new CancellationTokenSource();
        _catalog.On("/api/vacancies/1", async (_, ct) =>
        {
            await cts.CancelAsync();
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("unreachable");
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateAggregator().GetApplicationCardAsync(1, cts.Token));
    }

    [Fact]
    public async Task Vacancy_pipeline_survives_unavailable_catalog()
    {
        _catalog.Fail("/api/vacancies/1", new TaskCanceledException("timeout"));

        var pipeline = await CreateAggregator().GetVacancyPipelineAsync(1, CancellationToken.None);

        Assert.NotNull(pipeline);
        Assert.Null(pipeline.Vacancy);
        Assert.Equal(2, pipeline.Applications!.Total);
        Assert.Equal(1, pipeline.Applications.ByStatus["Rejected"]);
        Assert.Equal(2, pipeline.Interviews!.Rounds);
        Assert.Contains(pipeline.Sources, s => s is { Service: "vacancy-catalog-api", Status: "unavailable", Error: "timeout" });
        Assert.Single(pipeline.Warnings);
    }

    private RecruitmentAggregator CreateAggregator() => new(
        new HiringClient(new HttpClient(_hiring) { BaseAddress = new("http://recruitment-api") }),
        new CatalogClient(new HttpClient(_catalog) { BaseAddress = new("http://vacancy-catalog-api") }),
        new TalentProfilesClient(new HttpClient(_talent) { BaseAddress = new("http://talent-profiles-api") }),
        NullLogger<RecruitmentAggregator>.Instance);

    private static object Application() => new
    {
        id = 1, candidateId = 1, vacancyId = 1, vacancyTitle = "Senior .NET Developer", companyName = "Softonix",
        status = "Interview", score = 9, appliedAt = DateTime.UtcNow.AddDays(-10),
        history = new[]
        {
            new { fromStatus = (string?)null, toStatus = "Applied", changedAt = DateTime.UtcNow.AddDays(-10) },
            new { fromStatus = (string?)"Applied", toStatus = "Interview", changedAt = DateTime.UtcNow.AddDays(-5) },
        },
    };

    private static object Vacancy() => new
    {
        id = 1, title = "Senior .NET Developer",
        company = new { id = 1, name = "Softonix", industry = "IT" },
        department = new { id = 1, name = "Backend" },
        seniorityLevel = "Senior", employmentType = "FullTime", workMode = "Hybrid", city = "Lviv",
        salaryMin = 4500m, salaryMax = 6000m, currency = "USD", isOpen = true,
        skills = new[]
        {
            new { skillId = 1, skillName = "C#", requiredLevel = "Expert", isMandatory = true },
            new { skillId = 2, skillName = "English B2+", requiredLevel = "Advanced", isMandatory = true },
            new { skillId = 3, skillName = "Docker", requiredLevel = "Intermediate", isMandatory = false },
        },
    };

    private static object Note(string id, long applicationId, int round, double total, string recommendation) => new
    {
        id, applicationId, resumeId = "r1", vacancyTitle = "Senior .NET Developer", round, stage = "Technical",
        interviewerName = "Taras", totalScore = total, recommendation, commentsCount = 0, createdAt = DateTime.UtcNow,
    };

    private static object Notes(params object[] notes) => new { items = notes, page = 1, pageSize = 100, totalCount = notes.Length };

    private static object Resume(long candidateId) => new
    {
        id = "r1", candidateId, candidateFullName = "Olena Kravets", headline = "Senior .NET Developer",
        skills = new object[] { new { name = "c#", years = 7, level = "Expert" }, new { name = "Docker", years = 4 } },
        tags = new[] { "dotnet" },
    };
}
