namespace Recruitment.Bll.Services;

internal static class AuditDefaults
{
    /// <summary>Значення для аудиту (CreatedBy/ChangedBy), якщо клієнт не передав Actor.</summary>
    public const string Actor = "api";
}
