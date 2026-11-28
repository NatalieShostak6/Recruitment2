namespace Recruitment.Aggregator.Clients;

// Відповіді мікросервісів у тому вигляді, в якому їх бачить Aggregator: лише потрібні поля, власні типи
// (жодних посилань на проєкти сервісів — контракт це JSON). Enum-и сервіси віддають рядками.

// ---------- recruitment-api (Hiring, Лаб. 02) ----------

public sealed record HiringApplication(
    long Id,
    long CandidateId,
    long VacancyId,
    string VacancyTitle,
    string CompanyName,
    string Status,
    byte? Score,
    DateTime AppliedAt,
    DateTime? ClosedAt,
    IReadOnlyList<HiringStageChange>? History,
    HiringOffer? Offer);

public sealed record HiringStageChange(string? FromStatus, string ToStatus, DateTime ChangedAt, string? ChangedBy, string? Note);

public sealed record HiringOffer(decimal Salary, string Currency, DateOnly StartDate, string Status, DateTime? SentAt,
    DateTime? RespondedAt);

public sealed record HiringCandidate(long Id, string Email, string FullName, string? Phone, string Source,
    HiringCandidateProfile? Profile);

public sealed record HiringCandidateProfile(string? Headline, string? LinkedInUrl, decimal? ExpectedSalary, string Currency,
    bool ReadyToRelocate, int NoticePeriodDays);

public sealed record HiringBoardPage(IReadOnlyList<HiringBoardItem> Items, int Page, int PageSize, int TotalCount);

public sealed record HiringBoardItem(
    long ApplicationId,
    long CandidateId,
    string CandidateName,
    long VacancyId,
    string Status,
    byte? Score,
    DateTime AppliedAt,
    decimal? OfferSalary,
    string? OfferStatus);

// ---------- vacancy-catalog-api (Vacancy Catalog, Лаб. 03) ----------

public sealed record CatalogVacancy(
    long Id,
    string Title,
    CatalogCompany Company,
    CatalogDepartment? Department,
    string SeniorityLevel,
    string EmploymentType,
    string WorkMode,
    string? City,
    decimal? SalaryMin,
    decimal? SalaryMax,
    string Currency,
    bool IsOpen,
    DateTime? PublishedAt,
    IReadOnlyList<CatalogVacancySkill>? Skills);

public sealed record CatalogCompany(long Id, string Name, string? Industry);

public sealed record CatalogDepartment(long Id, string Name);

public sealed record CatalogVacancySkill(long SkillId, string SkillName, string RequiredLevel, bool IsMandatory);

// ---------- talent-profiles-api (Talent Profiles, Лаб. 04) ----------

public sealed record TalentPage<T>(IReadOnlyList<T> Items, int Page, int PageSize, long TotalCount);

public sealed record TalentInterviewNote(
    string Id,
    long ApplicationId,
    string ResumeId,
    string VacancyTitle,
    int Round,
    string Stage,
    string InterviewerName,
    double TotalScore,
    string Recommendation,
    int CommentsCount,
    DateTime CreatedAt);

public sealed record TalentResume(
    string Id,
    long CandidateId,
    string CandidateFullName,
    string? Headline,
    string? Summary,
    IReadOnlyList<TalentSkill>? Skills,
    IReadOnlyList<string>? Tags);

public sealed record TalentSkill(string Name, int? Years, string? Level);

public sealed record TalentVacancyStats(
    long VacancyId,
    string VacancyTitle,
    int Rounds,
    double AverageTotal,
    IReadOnlyDictionary<string, int> Recommendations);
