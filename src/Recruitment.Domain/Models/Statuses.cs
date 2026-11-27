namespace Recruitment.Domain.Models;

/// <summary>Статуси заявки (CK_Applications_Status). Допустимі переходи — у dbo.ApplicationStatusTransitions.</summary>
public static class ApplicationStatuses
{
    public const string Applied = "Applied";
    public const string Screening = "Screening";
    public const string Interview = "Interview";
    public const string Offer = "Offer";
    public const string Hired = "Hired";
    public const string Rejected = "Rejected";
    public const string Withdrawn = "Withdrawn";

    public static readonly IReadOnlyList<string> All =
        [Applied, Screening, Interview, Offer, Hired, Rejected, Withdrawn];

    /// <summary>Термінальні статуси — вихідних переходів немає.</summary>
    public static bool IsTerminal(string status) =>
        status is Hired or Rejected or Withdrawn;
}

/// <summary>Статуси офера (CK_Offers_Status).</summary>
public static class OfferStatuses
{
    public const string Draft = "Draft";
    public const string Sent = "Sent";
    public const string Accepted = "Accepted";
    public const string Declined = "Declined";
    public const string Expired = "Expired";
}
