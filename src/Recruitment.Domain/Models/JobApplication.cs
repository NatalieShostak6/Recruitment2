namespace Recruitment.Domain.Models;

/// <summary>
/// Заявка кандидата на вакансію — корінь агрегату «Заявка» (dbo.Applications).
/// VacancyTitle і CompanyName — ЗНІМОК на момент подання, ніколи не оновлюються.
/// </summary>
public class JobApplication
{
    public long Id { get; set; }
    public long CandidateId { get; set; }
    public long VacancyId { get; set; }
    public string VacancyTitle { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string Status { get; set; } = ApplicationStatuses.Applied;
    public byte? Score { get; set; }
    public DateTime AppliedAt { get; set; }
    public DateTime? ClosedAt { get; set; }

    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public bool IsDeleted { get; set; }

    /// <summary>Історія етапів (1:N, dbo.ApplicationStageHistory).</summary>
    public List<StageHistoryEntry> History { get; set; } = [];

    /// <summary>Офер (1:1, dbo.Offers) — може бути відсутній.</summary>
    public Offer? Offer { get; set; }
}

/// <summary>Запис історії етапів заявки.</summary>
public class StageHistoryEntry
{
    public long Id { get; set; }
    public long ApplicationId { get; set; }
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = string.Empty;
    public DateTime ChangedAt { get; set; }
    public string? ChangedBy { get; set; }
    public string? Note { get; set; }
}

/// <summary>Офер за заявкою (dbo.Offers, PK = FK на Applications).</summary>
public class Offer
{
    public long ApplicationId { get; set; }
    public decimal Salary { get; set; }
    public string Currency { get; set; } = Currencies.Usd;
    public DateTime StartDate { get; set; }
    public string Status { get; set; } = OfferStatuses.Draft;
    public DateTime? SentAt { get; set; }
    public DateTime? RespondedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

/// <summary>Рядок «дошки рекрутера» (результат usp_Application_Search).</summary>
public class ApplicationBoardItem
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
    public int TotalCount { get; set; }
}

/// <summary>Фільтр пошуку заявок.</summary>
public record ApplicationSearchFilter(long? VacancyId, string? Status, string? Search, int Page, int PageSize);

/// <summary>Сторінка результатів.</summary>
public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

/// <summary>Результат виклику usp_Application_ChangeStatus.</summary>
public record StatusChangeResult(long ApplicationId, string PreviousStatus, string CurrentStatus);
