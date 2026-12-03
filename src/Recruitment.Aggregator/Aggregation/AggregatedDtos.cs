namespace Recruitment.Aggregator.Aggregation;

// Агреговані DTO відображають БІЗНЕС-СЦЕНАРІЙ (картка заявки рекрутера, воронка вакансії), а не копіюють структури
// окремих сервісів. JSON — camelCase, null-значення не серіалізуються (секція, яку не вдалося завантажити, просто
// відсутня, а причина — у warnings/sources).

/// <summary>
/// Повна картка заявки: заявка й історія етапів (recruitment-api), кандидат (recruitment-api + резюме з
/// talent-profiles-api), актуальна вакансія (vacancy-catalog-api), співбесіди (talent-profiles-api) і збіг навичок
/// кандидата з вимогами вакансії (обчислюється тут, з даних двох сервісів).
/// </summary>
public sealed record ApplicationCardDto(
    ApplicationSection Application,
    CandidateSection? Candidate,
    VacancySection? Vacancy,
    InterviewsSection? Interviews,
    SkillMatchSection? SkillMatch,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<SourceStatusDto> Sources);

public sealed record ApplicationSection(
    long Id,
    string Status,
    byte? Score,
    DateTime AppliedAt,
    DateTime? ClosedAt,
    /* знімки на момент подання (Hiring зберігає їх у заявці) */
    string VacancyTitleAtApply,
    string CompanyNameAtApply,
    IReadOnlyList<StageChangeDto> History,
    OfferDto? Offer);

public sealed record StageChangeDto(string? From, string To, DateTime At, string? By, string? Note);

public sealed record OfferDto(decimal Salary, string Currency, DateOnly StartDate, string Status);

public sealed record CandidateSection(
    long Id,
    string FullName,
    string? Email,
    string? Phone,
    string? Source,
    string? Headline,
    decimal? ExpectedSalary,
    string? SalaryCurrency,
    bool? ReadyToRelocate,
    string? ResumeId,
    string? ResumeSummary,
    IReadOnlyList<CandidateSkillDto>? Skills,
    IReadOnlyList<string>? Tags);

public sealed record CandidateSkillDto(string Name, int? Years, string? Level);

public sealed record VacancySection(
    long Id,
    string Title,
    string Company,
    string? Department,
    string Seniority,
    string EmploymentType,
    string WorkMode,
    string? City,
    SalaryRangeDto Salary,
    bool IsOpen,
    DateTime? PublishedAt,
    IReadOnlyList<RequiredSkillDto> RequiredSkills);

public sealed record SalaryRangeDto(decimal? Min, decimal? Max, string Currency);

public sealed record RequiredSkillDto(string Name, string Level, bool Mandatory);

public sealed record InterviewsSection(
    int Rounds,
    double? AverageScore,
    string? LatestRecommendation,
    IReadOnlyList<InterviewRoundDto> Notes);

public sealed record InterviewRoundDto(
    string Id,
    int Round,
    string Stage,
    string Interviewer,
    double TotalScore,
    string Recommendation,
    int Comments,
    DateTime HeldAt);

public sealed record SkillMatchSection(
    int RequiredCount,
    int MatchedCount,
    int MatchPercent,
    IReadOnlyList<string> Matched,
    IReadOnlyList<string> MissingMandatory,
    IReadOnlyList<string> MissingOptional);

/// <summary>Воронка вакансії: вакансія (каталог) + заявки на неї (Hiring) + підсумки співбесід (Talent Profiles).</summary>
public sealed record VacancyPipelineDto(
    long VacancyId,
    VacancySection? Vacancy,
    PipelineSection? Applications,
    InterviewStatsSection? Interviews,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<SourceStatusDto> Sources);

public sealed record PipelineSection(
    int Total,
    IReadOnlyDictionary<string, int> ByStatus,
    IReadOnlyList<PipelineCandidateDto> Candidates);

public sealed record PipelineCandidateDto(
    long ApplicationId,
    long CandidateId,
    string CandidateName,
    string Status,
    byte? Score,
    DateTime AppliedAt,
    string? OfferStatus);

public sealed record InterviewStatsSection(int Rounds, double AverageScore, IReadOnlyDictionary<string, int> Recommendations);

/// <summary>
/// Як відпрацював кожен виклик: <c>ok</c> / <c>not-found</c> / <c>unavailable</c> / <c>skipped</c> і тривалість —
/// видно, що виклики йшли паралельно (тривалість відповіді ≈ найповільніший виклик, а не їх сума).
/// <para>
/// Лаб. 06: <c>transport</c> — <c>grpc</c> або <c>http</c>; <c>cache</c> — що відповів кеш сервісу (trailer
/// <c>x-cache</c> / заголовок <c>X-Cache</c>, наприклад <c>vacancy=HIT-L1</c>); немає — сервіс цей запит не кешує.
/// </para>
/// </summary>
public sealed record SourceStatusDto(string Service, string Resource, string Status, long ElapsedMs, string? Error,
    string? Transport = null, string? Cache = null);
