namespace TalentProfiles.Domain.Common;

/// <summary>
/// Базовий Value Object (як <c>SeedWork/ValueObject</c> в eShop): немає власної ідентичності,
/// два об'єкти рівні, коли рівні всі їхні компоненти. Нащадки незмінні — без setter-ів, з валідацією в конструкторі.
/// </summary>
public abstract class ValueObject : IEquatable<ValueObject>
{
    protected abstract IEnumerable<object?> GetEqualityComponents();

    public bool Equals(ValueObject? other) =>
        other is not null
        && GetType() == other.GetType()
        && GetEqualityComponents().SequenceEqual(other.GetEqualityComponents());

    public override bool Equals(object? obj) => Equals(obj as ValueObject);

    public override int GetHashCode() =>
        GetEqualityComponents().Aggregate(0, (hash, part) => HashCode.Combine(hash, part));

    public static bool operator ==(ValueObject? left, ValueObject? right) => Equals(left, right);

    public static bool operator !=(ValueObject? left, ValueObject? right) => !Equals(left, right);
}
