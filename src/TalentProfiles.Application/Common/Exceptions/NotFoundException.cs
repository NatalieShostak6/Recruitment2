namespace TalentProfiles.Application.Common.Exceptions;

/// <summary>Документ із таким Id не існує. API повертає 404.</summary>
public sealed class NotFoundException(string resource, object key)
    : Exception($"{resource} '{key}' was not found.");
