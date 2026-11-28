namespace TalentProfiles.Domain.Exceptions;

/// <summary>Порушення бізнес-правила (інваріанта) сутності або Value Object. API повертає 400.</summary>
public class DomainException(string message) : Exception(message);
