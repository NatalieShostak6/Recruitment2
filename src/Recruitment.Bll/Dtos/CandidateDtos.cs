using System.ComponentModel.DataAnnotations;

namespace Recruitment.Bll.Dtos;

/// <summary>Кандидат (відповідь API).</summary>
public sealed class CandidateDto
{
    public long Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string Source { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    /// <summary>ROWVERSION у Base64 — передайте її в PUT для оптимістичної конкурентності.</summary>
    public string? RowVersion { get; set; }

    public CandidateProfileDto? Profile { get; set; }
}

public sealed class CandidateProfileDto
{
    public string? Headline { get; set; }
    public string? LinkedInUrl { get; set; }
    public decimal? ExpectedSalary { get; set; }
    public string Currency { get; set; } = string.Empty;
    public bool ReadyToRelocate { get; set; }
    public int NoticePeriodDays { get; set; }
}

/// <summary>Профіль у запитах створення/оновлення.</summary>
public sealed class CandidateProfileInputDto
{
    [StringLength(200)]
    public string? Headline { get; set; }

    [Url, StringLength(300)]
    public string? LinkedInUrl { get; set; }

    [Range(typeof(decimal), "0.01", "1000000000", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public decimal? ExpectedSalary { get; set; }

    [Required, AllowedValues("USD", "EUR", "UAH")]
    public string Currency { get; set; } = "USD";

    public bool ReadyToRelocate { get; set; }

    [Range(0, 180)]
    public int NoticePeriodDays { get; set; } = 14;
}

/// <summary>Створення кандидата (разом із профілем — в одній транзакції).</summary>
public sealed class CreateCandidateDto
{
    /// <summary>Email; формат узгоджено з CK_Candidates_Email (… @ … . ≥2 символи).</summary>
    [Required, StringLength(256)]
    [RegularExpression(@"^[^@\s]+@[^@\s]+\.[^@\s]{2,}$", ErrorMessage = "Email has an invalid format.")]
    public string Email { get; set; } = string.Empty;

    [Required, StringLength(200, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Phone, StringLength(30)]
    public string? Phone { get; set; }

    [Required, AllowedValues("Website", "Referral", "LinkedIn", "JobBoard", "Event")]
    public string Source { get; set; } = "Website";

    public CandidateProfileInputDto? Profile { get; set; }

    /// <summary>Хто виконує дію (аудит CreatedBy).</summary>
    [StringLength(100)]
    public string? Actor { get; set; }
}

/// <summary>Оновлення кандидата. Email незмінний (ключ ідентифікації кандидата).</summary>
public sealed class UpdateCandidateDto
{
    [Required, StringLength(200, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Phone, StringLength(30)]
    public string? Phone { get; set; }

    [Required, AllowedValues("Website", "Referral", "LinkedIn", "JobBoard", "Event")]
    public string Source { get; set; } = "Website";

    public CandidateProfileInputDto? Profile { get; set; }

    /// <summary>RowVersion з останнього GET (Base64). Якщо запис змінено іншим користувачем — 409.</summary>
    [Required]
    public string RowVersion { get; set; } = string.Empty;

    [StringLength(100)]
    public string? Actor { get; set; }
}
