using System.Diagnostics;
using System.Text.Json;
using Grpc.Core;
using Polly.CircuitBreaker;
using Polly.Timeout;
using Recruitment.Aggregator.Clients;

namespace Recruitment.Aggregator.Aggregation;

/// <summary>
/// Aggregator Pattern: композиція даних трьох мікросервісів в одну відповідь.
/// <list type="bullet">
/// <item>незалежні виклики виконуються ОДНОЧАСНО — <see cref="Task.WhenAll(Task[])"/> (без Task.WaitAll / .Result,
/// які блокують потоки);</item>
/// <item>кожен виклик обгорнутий у <see cref="CallAsync{T}"/>: логування «Calling … / … responded in N ms» і
/// перетворення помилки (connection refused, timeout, 5xx, circuit open) на попередження — недоступність одного
/// сервісу не «валить» весь запит;</item>
/// <item>CancellationToken передається в усі виклики: клієнт скасував запит — зупиняються й вихідні;</item>
/// <item>агреговані дані перевіряються на узгодженість (дані справді належать цій заявці/вакансії);</item>
/// <item>власні spans (ActivitySource) — бізнес-операція видна в trace як окремий вузол з тегами.</item>
/// </list>
/// </summary>
public sealed class RecruitmentAggregator(
    IHiringSource hiring,
    ICatalogSource catalog,
    ITalentProfilesSource talent,
    ILogger<RecruitmentAggregator> logger)
{
    /// <summary>Збігається з ім'ям застосунку — ServiceDefaults підключає цей ActivitySource до OpenTelemetry.</summary>
    public const string ActivitySourceName = "Recruitment.Aggregator";

    private static readonly ActivitySource Source = new(ActivitySourceName);

    /// <summary>
    /// Картка заявки. Заявка обов'язкова (без неї агрегувати нічого): її немає → <c>null</c> (404),
    /// recruitment-api недоступний → <see cref="UpstreamUnavailableException"/> (503).
    /// Далі кандидат, вакансія та співбесіди+резюме завантажуються паралельно; кожна частина — опційна.
    /// </summary>
    public async Task<ApplicationCardDto?> GetApplicationCardAsync(long applicationId, CancellationToken cancellationToken)
    {
        using var activity = Source.StartActivity("BuildApplicationCard");
        activity?.SetTag("application.id", applicationId);

        var applicationCall = await CallAsync(Upstreams.Hiring, $"application {applicationId}",
            () => hiring.GetApplicationAsync(applicationId, cancellationToken), cancellationToken);

        if (applicationCall.State == SourceState.Unavailable)
        {
            throw new UpstreamUnavailableException(Upstreams.Hiring, applicationCall.Error);
        }

        if (applicationCall.Value is not { } application)
        {
            return null;
        }

        activity?.SetTag("candidate.id", application.CandidateId);
        activity?.SetTag("vacancy.id", application.VacancyId);

        // Паралельно: три незалежні гілки, загальний час ≈ найповільніша з них.
        var candidateTask = CallAsync(Upstreams.Hiring, $"candidate {application.CandidateId}",
            () => hiring.GetCandidateAsync(application.CandidateId, cancellationToken), cancellationToken);
        var vacancyTask = CallAsync(Upstreams.Catalog, $"vacancy {application.VacancyId}",
            () => catalog.GetVacancyAsync(application.VacancyId, cancellationToken), cancellationToken);
        var talentTask = LoadInterviewsAndResumeAsync(applicationId, cancellationToken);

        await Task.WhenAll(candidateTask, vacancyTask, talentTask);

        var candidateCall = await candidateTask;
        var vacancyCall = await vacancyTask;
        var (notesCall, resumeCall) = await talentTask;

        var warnings = new List<string>();
        CollectWarnings(warnings, candidateCall, vacancyCall, notesCall, resumeCall);

        // Узгодженість: у картку потрапляє лише те, що справді стосується ЦІЄЇ заявки.
        var candidate = candidateCall.Value;
        if (candidate is not null && candidate.Id != application.CandidateId)
        {
            warnings.Add($"recruitment-api returned candidate {candidate.Id} instead of {application.CandidateId}; ignored.");
            candidate = null;
        }

        var vacancy = vacancyCall.Value;
        if (vacancy is not null && vacancy.Id != application.VacancyId)
        {
            warnings.Add($"vacancy-catalog-api returned vacancy {vacancy.Id} instead of {application.VacancyId}; ignored.");
            vacancy = null;
        }

        if (vacancy is not null && !string.Equals(vacancy.Title, application.VacancyTitle, StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add($"Vacancy {vacancy.Id} was renamed after the application: '{application.VacancyTitle}' -> '{vacancy.Title}'.");
        }

        var notes = notesCall.Value;
        if (notes is not null && notes.Any(n => n.ApplicationId != applicationId))
        {
            warnings.Add("talent-profiles-api returned interview notes of other applications; they were ignored.");
            notes = notes.Where(n => n.ApplicationId == applicationId).ToList();
        }

        var resume = resumeCall.Value;
        if (resume is not null && resume.CandidateId != application.CandidateId)
        {
            warnings.Add($"Resume {resume.Id} belongs to candidate {resume.CandidateId}, not {application.CandidateId}; ignored.");
            resume = null;
        }

        var vacancySection = vacancy is null ? null : ToVacancySection(vacancy);
        var card = new ApplicationCardDto(
            ToApplicationSection(application),
            ToCandidateSection(candidate, resume),
            vacancySection,
            notes is null ? null : ToInterviewsSection(notes),
            ToSkillMatch(vacancySection, resume),
            warnings,
            [applicationCall.ToStatus(), candidateCall.ToStatus(), vacancyCall.ToStatus(), notesCall.ToStatus(),
                resumeCall.ToStatus()]);

        Annotate(activity, card.Sources, warnings);
        logger.LogInformation(
            "Application card {ApplicationId} built: {SourcesOk}/{SourcesTotal} sources ok, {WarningsCount} warnings",
            applicationId, card.Sources.Count(s => s.Status == "ok"), card.Sources.Count, warnings.Count);
        return card;
    }

    /// <summary>
    /// Воронка вакансії: усі три сервіси опитуються одночасно (повний fan-out). <c>null</c> — вакансії немає ні в
    /// каталозі, ні в заявках; усі три сервіси недоступні — <see cref="UpstreamUnavailableException"/>.
    /// </summary>
    public async Task<VacancyPipelineDto?> GetVacancyPipelineAsync(long vacancyId, CancellationToken cancellationToken)
    {
        using var activity = Source.StartActivity("BuildVacancyPipeline");
        activity?.SetTag("vacancy.id", vacancyId);

        var vacancyTask = CallAsync(Upstreams.Catalog, $"vacancy {vacancyId}",
            () => catalog.GetVacancyAsync(vacancyId, cancellationToken), cancellationToken);
        var applicationsTask = CallAsync(Upstreams.Hiring, $"applications for vacancy {vacancyId}",
            () => hiring.GetApplicationsForVacancyAsync(vacancyId, cancellationToken), cancellationToken);
        var statsTask = CallAsync(Upstreams.TalentProfiles, "interview stats by vacancy",
            () => talent.GetInterviewStatsAsync(vacancyId, cancellationToken), cancellationToken);

        await Task.WhenAll(vacancyTask, applicationsTask, statsTask);

        var vacancyCall = await vacancyTask;
        var applicationsCall = await applicationsTask;
        var statsCall = await statsTask;

        if (vacancyCall.State == SourceState.Unavailable && applicationsCall.State == SourceState.Unavailable
                                                         && statsCall.State == SourceState.Unavailable)
        {
            throw new UpstreamUnavailableException("all services", "no source responded");
        }

        var applications = applicationsCall.Value?.Where(a => a.VacancyId == vacancyId).ToList();
        if (vacancyCall.State == SourceState.NotFound && applications is { Count: 0 })
        {
            return null;
        }

        var warnings = new List<string>();
        CollectWarnings(warnings, vacancyCall, applicationsCall, statsCall);
        if (applicationsCall.Value is not null && applications!.Count != applicationsCall.Value.Count)
        {
            warnings.Add("recruitment-api returned applications of other vacancies; they were ignored.");
        }

        var stats = statsCall.Value?.FirstOrDefault(s => s.VacancyId == vacancyId);
        var pipeline = new VacancyPipelineDto(
            vacancyId,
            vacancyCall.Value is { } vacancy && vacancy.Id == vacancyId ? ToVacancySection(vacancy) : null,
            applications is null ? null : ToPipelineSection(applications),
            statsCall.Value is null
                ? null
                : stats is null
                    ? new InterviewStatsSection(0, 0, new Dictionary<string, int>())
                    : new InterviewStatsSection(stats.Rounds, stats.AverageTotal, stats.Recommendations),
            warnings,
            [vacancyCall.ToStatus(), applicationsCall.ToStatus(), statsCall.ToStatus()]);

        Annotate(activity, pipeline.Sources, warnings);
        return pipeline;
    }

    /// <summary>Нотатки співбесід, потім резюме за їх resumeId (Talent Profiles не шукає резюме за candidateId).</summary>
    private async Task<(SourceCall<IReadOnlyList<TalentInterviewNote>> Notes, SourceCall<TalentResume> Resume)>
        LoadInterviewsAndResumeAsync(long applicationId, CancellationToken cancellationToken)
    {
        var notes = await CallAsync(Upstreams.TalentProfiles, $"interview notes of application {applicationId}",
            () => talent.GetInterviewNotesAsync(applicationId, cancellationToken), cancellationToken);

        var resumeId = notes.Value?
            .Where(n => n.ApplicationId == applicationId)
            .Select(n => n.ResumeId)
            .FirstOrDefault(id => !string.IsNullOrWhiteSpace(id));

        if (resumeId is null)
        {
            return (notes, SourceCall<TalentResume>.Skip(Upstreams.TalentProfiles, "resume",
                notes.State == SourceState.Unavailable
                    ? "talent-profiles-api is unavailable"
                    : "no interview note of this application references a resume"));
        }

        var resume = await CallAsync(Upstreams.TalentProfiles, $"resume {resumeId}",
            () => talent.GetResumeAsync(resumeId, cancellationToken), cancellationToken);
        return (notes, resume);
    }

    /// <summary>
    /// Один виклик сервісу: лог до/після, тривалість, помилка → стан Unavailable замість винятку. Транспорт (grpc/http)
    /// і відповідь кешу сервісу (HIT-L1 / HIT-L2 / MISS) джерело повідомляє через <see cref="UpstreamCallInfo"/>.
    /// </summary>
    private async Task<SourceCall<T>> CallAsync<T>(string service, string resource, Func<Task<T?>> call,
        CancellationToken cancellationToken) where T : class
    {
        // Async-метод: значення AsyncLocal, встановлене тут, бачать лише цей виклик і його джерело — паралельні
        // гілки Task.WhenAll мають кожна свій об'єкт.
        var info = UpstreamCallInfo.Begin();
        logger.LogInformation("Calling {Service} for {Resource}", service, resource);
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var value = await call();
            logger.LogInformation(
                "{Service} responded in {ElapsedMs} ms via {Transport} ({Resource}: {Outcome}, cache: {CacheStatus})",
                service, stopwatch.ElapsedMilliseconds, info.Transport, resource, value is null ? "not found" : "ok",
                info.Cache ?? "n/a");
            return new SourceCall<T>(service, resource, value is null ? SourceState.NotFound : SourceState.Ok, value,
                stopwatch.ElapsedMilliseconds, null, info.Transport, info.Cache);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Клієнт НЕ скасовував запит — отже, проблема на боці сервісу. Скасування клієнтом — летить далі.
            var reason = Describe(exception);
            logger.LogWarning(exception,
                "{Service} is unavailable: {Resource} failed after {ElapsedMs} ms via {Transport} ({Reason})",
                service, resource, stopwatch.ElapsedMilliseconds, info.Transport, reason);
            return new SourceCall<T>(service, resource, SourceState.Unavailable, null, stopwatch.ElapsedMilliseconds,
                reason, info.Transport, null);
        }
    }

    internal static string Describe(Exception exception) => exception switch
    {
        // ---- REST (typed HttpClient + resilience handler) ----
        HttpRequestException { StatusCode: { } status } => $"HTTP {(int)status}",
        HttpRequestException => "connection failed",
        TimeoutRejectedException => "timeout",
        BrokenCircuitException => "circuit breaker is open",
        JsonException => "invalid response",
        // ---- gRPC ----
        RpcException { StatusCode: StatusCode.DeadlineExceeded } => "timeout",
        RpcException { StatusCode: StatusCode.Unavailable, Status.DebugException: HttpRequestException } =>
            "connection failed",
        RpcException rpc => $"gRPC {rpc.StatusCode}",
        // Deadline gRPC-каналу з ThrowOperationCanceledOnCancellation і таймаут HttpClient — скасування,
        // якого клієнт не просив (його токен не скасовано — див. фільтр у CallAsync).
        OperationCanceledException => "timeout",
        _ => exception.GetType().Name,
    };

    private static void CollectWarnings(List<string> warnings, params ISourceCall[] calls)
    {
        foreach (var call in calls)
        {
            switch (call.State)
            {
                case SourceState.Unavailable:
                    warnings.Add($"{call.Service} is unavailable: {call.Resource} was not loaded ({call.Error}).");
                    break;
                case SourceState.NotFound:
                    warnings.Add($"{call.Resource} was not found in {call.Service}.");
                    break;
            }
        }
    }

    private static void Annotate(Activity? activity, IReadOnlyList<SourceStatusDto> sources, List<string> warnings)
    {
        if (activity is null)
        {
            return;
        }

        activity.SetTag("aggregator.partial", warnings.Count > 0);
        activity.SetTag("aggregator.warnings", warnings.Count);
        foreach (var source in sources.Where(s => s.Status == "unavailable"))
        {
            activity.AddEvent(new ActivityEvent("source.unavailable", tags: new ActivityTagsCollection
            {
                ["service"] = source.Service,
                ["resource"] = source.Resource,
                ["error"] = source.Error,
            }));
        }
    }

    // ---------- мапінг у бізнес-DTO ----------

    private static ApplicationSection ToApplicationSection(HiringApplication application) => new(
        application.Id,
        application.Status,
        application.Score,
        application.AppliedAt,
        application.ClosedAt,
        application.VacancyTitle,
        application.CompanyName,
        (application.History ?? [])
            .OrderBy(h => h.ChangedAt)
            .Select(h => new StageChangeDto(h.FromStatus, h.ToStatus, h.ChangedAt, h.ChangedBy, h.Note))
            .ToList(),
        application.Offer is { } offer ? new OfferDto(offer.Salary, offer.Currency, offer.StartDate, offer.Status) : null);

    private static CandidateSection? ToCandidateSection(HiringCandidate? candidate, TalentResume? resume)
    {
        if (candidate is null && resume is null)
        {
            return null;
        }

        var profile = candidate?.Profile;
        return new CandidateSection(
            candidate?.Id ?? resume!.CandidateId,
            candidate?.FullName ?? resume!.CandidateFullName,
            candidate?.Email,
            candidate?.Phone,
            candidate?.Source,
            resume?.Headline ?? profile?.Headline,
            profile?.ExpectedSalary,
            profile?.ExpectedSalary is null ? null : profile.Currency,
            profile?.ReadyToRelocate,
            resume?.Id,
            resume?.Summary,
            resume?.Skills?.Select(s => new CandidateSkillDto(s.Name, s.Years, s.Level)).ToList(),
            resume?.Tags);
    }

    private static VacancySection ToVacancySection(CatalogVacancy vacancy) => new(
        vacancy.Id,
        vacancy.Title,
        vacancy.Company.Name,
        vacancy.Department?.Name,
        vacancy.SeniorityLevel,
        vacancy.EmploymentType,
        vacancy.WorkMode,
        vacancy.City,
        new SalaryRangeDto(vacancy.SalaryMin, vacancy.SalaryMax, vacancy.Currency),
        vacancy.IsOpen,
        vacancy.PublishedAt,
        (vacancy.Skills ?? [])
            .Select(s => new RequiredSkillDto(s.SkillName, s.RequiredLevel, s.IsMandatory))
            .ToList());

    private static InterviewsSection ToInterviewsSection(IReadOnlyList<TalentInterviewNote> notes)
    {
        var ordered = notes.OrderBy(n => n.Round).ToList();
        return new InterviewsSection(
            ordered.Count,
            ordered.Count == 0 ? null : Math.Round(ordered.Average(n => n.TotalScore), 1),
            ordered.LastOrDefault()?.Recommendation,
            ordered.Select(n => new InterviewRoundDto(n.Id, n.Round, n.Stage, n.InterviewerName, n.TotalScore,
                n.Recommendation, n.CommentsCount, n.CreatedAt)).ToList());
    }

    /// <summary>Вимоги вакансії (каталог) проти навичок з резюме (Talent Profiles) — дані двох сервісів.</summary>
    private static SkillMatchSection? ToSkillMatch(VacancySection? vacancy, TalentResume? resume)
    {
        if (vacancy is null || resume?.Skills is null || vacancy.RequiredSkills.Count == 0)
        {
            return null;
        }

        var candidateSkills = resume.Skills.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var matched = vacancy.RequiredSkills.Where(s => candidateSkills.Contains(s.Name)).Select(s => s.Name).ToList();
        var missing = vacancy.RequiredSkills.Where(s => !candidateSkills.Contains(s.Name)).ToList();

        return new SkillMatchSection(
            vacancy.RequiredSkills.Count,
            matched.Count,
            (int)Math.Round(100.0 * matched.Count / vacancy.RequiredSkills.Count),
            matched,
            missing.Where(s => s.Mandatory).Select(s => s.Name).ToList(),
            missing.Where(s => !s.Mandatory).Select(s => s.Name).ToList());
    }

    private static PipelineSection ToPipelineSection(IReadOnlyList<HiringBoardItem> applications) => new(
        applications.Count,
        applications.GroupBy(a => a.Status).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Count()),
        applications
            .OrderByDescending(a => a.Score ?? 0).ThenBy(a => a.AppliedAt)
            .Select(a => new PipelineCandidateDto(a.ApplicationId, a.CandidateId, a.CandidateName, a.Status, a.Score,
                a.AppliedAt, a.OfferStatus))
            .ToList());
}
