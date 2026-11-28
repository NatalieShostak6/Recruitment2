namespace Recruitment.Domain.Models;

/// <summary>Кандидат — корінь агрегату «Кандидат» (таблиця dbo.Candidates).</summary>
public class Candidate
{
    public long Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string Source { get; set; } = CandidateSources.Website;

    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public bool IsDeleted { get; set; }

    /// <summary>ROWVERSION — для оптимістичної конкурентності під час оновлення.</summary>
    public byte[]? RowVersion { get; set; }

    /// <summary>Профіль (зв'язок 1:1, dbo.CandidateProfiles).</summary>
    public CandidateProfile? Profile { get; set; }
}

/// <summary>Профіль кандидата (dbo.CandidateProfiles, PK = FK на Candidates).</summary>
public class CandidateProfile
{
    public long CandidateId { get; set; }
    public string? Headline { get; set; }
    public string? LinkedInUrl { get; set; }
    public decimal? ExpectedSalary { get; set; }
    public string Currency { get; set; } = Currencies.Usd;
    public bool ReadyToRelocate { get; set; }
    public int NoticePeriodDays { get; set; } = 14;
}

public static class CandidateSources
{
    public const string Website = "Website";
    public const string Referral = "Referral";
    public const string LinkedIn = "LinkedIn";
    public const string JobBoard = "JobBoard";
    public const string Event = "Event";
}

public static class Currencies
{
    public const string Usd = "USD";
    public const string Eur = "EUR";
    public const string Uah = "UAH";
}
