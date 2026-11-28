using System.Text.RegularExpressions;
using TalentProfiles.Domain.Common;
using TalentProfiles.Domain.Exceptions;

namespace TalentProfiles.Domain.ValueObjects;

/// <summary>
/// Контакти кандидата — вкладений документ <c>contact: { phone?, city?, links: { linkedin, github, ... } }</c>.
/// <c>links</c> — відкритий набір «назва → URL»: у Лаб. 01 різні резюме мають різні посилання.
/// </summary>
public sealed partial class ContactInfo : ValueObject
{
    public const int MaxLinks = 10;

    private readonly SortedDictionary<string, string> _links;

    public string? Phone { get; }
    public string? City { get; }
    public IReadOnlyDictionary<string, string> Links => _links;

    public ContactInfo(string? phone, string? city, IReadOnlyDictionary<string, string>? links = null)
    {
        Phone = Guard.Optional(phone, "Phone", 20);
        if (Phone is not null && !PhonePattern().IsMatch(Phone))
        {
            throw new DomainException("Phone must contain 7-15 digits and may start with '+'.");
        }

        City = Guard.Optional(city, "City", 100);

        _links = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, url) in links ?? new Dictionary<string, string>())
        {
            var key = Guard.Required(name, "Link name", 30);
            if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            {
                throw new DomainException($"Link '{key}' must be an absolute http(s) URL.");
            }

            _links[key] = uri.OriginalString;
        }

        if (_links.Count > MaxLinks)
        {
            throw new DomainException($"At most {MaxLinks} links are allowed.");
        }

        if (Phone is null && City is null && _links.Count == 0)
        {
            throw new DomainException("Contact must have at least a phone, a city or a link.");
        }
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Phone;
        yield return City;
        foreach (var (name, url) in _links)
        {
            yield return name;
            yield return url;
        }
    }

    [GeneratedRegex(@"^\+?[0-9]{7,15}$")]
    private static partial Regex PhonePattern();
}
