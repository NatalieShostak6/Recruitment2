using TalentProfiles.Domain.Common;

namespace TalentProfiles.Domain.ValueObjects;

/// <summary>
/// Коментар до нотатки — елемент вкладеного масиву <c>comments: [{ author, text, createdAt }]</c>.
/// Власного Id немає (як і в Лаб. 01): коментар не існує поза нотаткою і після запису не змінюється.
/// </summary>
public sealed class Comment : ValueObject
{
    public const int MaxTextLength = 2000;

    public string Author { get; }
    public string Text { get; }
    public DateTime CreatedAt { get; }

    public Comment(string author, string text, DateTime createdAt)
    {
        Author = Guard.Required(author, "Comment author", 100);
        Text = Guard.Required(text, "Comment text", MaxTextLength);
        CreatedAt = createdAt.Kind == DateTimeKind.Utc ? createdAt : createdAt.ToUniversalTime();
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Author;
        yield return Text;
        yield return CreatedAt;
    }
}
