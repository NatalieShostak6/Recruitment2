using System.ComponentModel.DataAnnotations;

namespace Recruitment.Bll.Dtos;

/// <summary>Заявка (коротко).</summary>
public class ApplicationDto
{
    public long Id { get; set; }
    public long CandidateId { get; set; }
    public long VacancyId { get; set; }

    /// <summary>Знімок назви вакансії на момент подання.</summary>
    public string VacancyTitle { get; set; } = string.Empty;

    /// <summary>Знімок назви компанії на момент подання.</summary>
    public string CompanyName { get; set; } = string.Empty;

    public string Status { get; set; } = string.Empty;
    public byte? Score { get; set; }
    public DateTime AppliedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
}

/// <summary>Заявка з історією етапів і офером.</summary>
public sealed class ApplicationDetailsDto : ApplicationDto
{
    public IReadOnlyList<StageHistoryDto> History { get; set; } = [];
    public OfferDto? Offer { get; set; }
}

public sealed class StageHistoryDto
{
    public long Id { get; set; }
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = string.Empty;
    public DateTime ChangedAt { get; set; }
    public string? ChangedBy { get; set; }
    public string? Note { get; set; }
}

public sealed class OfferDto
{
    public long ApplicationId { get; set; }
    public decimal Salary { get; set; }
    public string Currency { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime? SentAt { get; set; }
    public DateTime? RespondedAt { get; set; }
}

/// <summary>Рядок дошки рекрутера (пошук).</summary>
public sealed class ApplicationBoardItemDto
{
    public long ApplicationId { get; set; }
    public long CandidateId { get; set; }
    public string CandidateName { get; set; } = string.Empty;
    public string CandidateEmail { get; set; } = string.Empty;
    public long VacancyId { get; set; }
    public string VacancyTitle { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public byte? Score { get; set; }
    public DateTime AppliedAt { get; set; }
    public decimal? OfferSalary { get; set; }
    public string? OfferStatus { get; set; }
}

public sealed class PagedResultDto<T>
{
    public IReadOnlyList<T> Items { get; set; } = [];
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
}

/// <summary>Параметри пошуку заявок (query string).</summary>
public sealed class ApplicationSearchQuery
{
    [Range(1, long.MaxValue)]
    public long? VacancyId { get; set; }

    [AllowedValues(null, "Applied", "Screening", "Interview", "Offer", "Hired", "Rejected", "Withdrawn")]
    public string? Status { get; set; }

    [StringLength(100)]
    public string? Search { get; set; }

    [Range(1, int.MaxValue)]
    public int Page { get; set; } = 1;

    [Range(1, 200)]
    public int PageSize { get; set; } = 20;
}

/// <summary>Подання заявки. Назва вакансії й компанії беруться з довідника як знімок.</summary>
public sealed class CreateApplicationDto
{
    [Range(1, long.MaxValue)]
    public long CandidateId { get; set; }

    [Range(1, long.MaxValue)]
    public long VacancyId { get; set; }

    [StringLength(100)]
    public string? Actor { get; set; }
}

/// <summary>Оновлення заявки (оцінка рекрутера).</summary>
public sealed class UpdateApplicationDto
{
    /// <summary>Оцінка 1..10 або null, щоб прибрати оцінку.</summary>
    [Range(1, 10)]
    public byte? Score { get; set; }

    [StringLength(100)]
    public string? Actor { get; set; }
}

/// <summary>
/// Зміна статусу через статусну машину. "Offer" і "Hired" тут недоступні:
/// для них є окремі бізнес-операції (POST .../offer та POST .../hire).
/// </summary>
public sealed class ChangeStatusDto
{
    [Required, AllowedValues("Screening", "Interview", "Rejected", "Withdrawn")]
    public string Status { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Note { get; set; }

    [StringLength(100)]
    public string? Actor { get; set; }
}

/// <summary>Створення офера (можливе лише з етапу Interview).</summary>
public sealed class CreateOfferDto
{
    [Range(typeof(decimal), "0.01", "1000000000", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public decimal Salary { get; set; }

    [Required, AllowedValues("USD", "EUR", "UAH")]
    public string Currency { get; set; } = "USD";

    [Required]
    public DateOnly? StartDate { get; set; }

    [StringLength(100)]
    public string? Actor { get; set; }
}

/// <summary>Найм кандидата (транзакційна бізнес-операція).</summary>
public sealed class HireDto
{
    [StringLength(500)]
    public string? Note { get; set; }

    [StringLength(100)]
    public string? Actor { get; set; }
}

/// <summary>Результат найму: що змінилося в одній транзакції.</summary>
public sealed class HireResultDto
{
    public long ApplicationId { get; set; }
    public long CandidateId { get; set; }
    public long VacancyId { get; set; }
    public string PreviousStatus { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string OfferStatus { get; set; } = string.Empty;
    public bool VacancyClosed { get; set; }

    /// <summary>Інші активні заявки на цю вакансію, автоматично переведені в Rejected.</summary>
    public IReadOnlyList<long> AutoRejectedApplicationIds { get; set; } = [];
}
