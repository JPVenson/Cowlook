using Cowlook.Core.Contacts;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Finds contacts that are probably the same person, and makes one out of several.</summary>
internal static class ContactMatches
{
    /// <summary>The same address, or the same name of at least two words. A person decides whether it is true.</summary>
    /// <returns>Groups of at least two. In each the one with most in it comes first.</returns>
    public static IReadOnlyList<IReadOnlyList<ContactDto>> Find(IReadOnlyList<ContactDto> contacts)
    {
        var groupOf = Enumerable.Range(0, contacts.Count).ToArray();
        var first = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (index, contact) in contacts.Index())
        {
            foreach (var key in KeysOf(contact.Summary))
            {
                if (!first.TryAdd(key, index))
                {
                    groupOf[RootOf(index)] = RootOf(first[key]);
                }
            }
        }

        return [.. contacts.Index().GroupBy(entry => RootOf(entry.Index), entry => entry.Item).Where(group => group.Count() > 1)
            .Select(group => (IReadOnlyList<ContactDto>)[.. group.OrderByDescending(contact => contact.Summary.HasPhoto).ThenByDescending(contact => contact.Summary.SearchText.Length)])];

        int RootOf(int index)
        {
            while (groupOf[index] != index)
            {
                index = groupOf[index] = groupOf[groupOf[index]];
            }

            return index;
        }
    }

    /// <summary>What the one gets from the others: everything it has not got. What it has stays.</summary>
    public static ContactPatch Combine(Contact contact, IReadOnlyList<Contact> others, byte[]? photo)
    {
        var all = others.Prepend(contact).ToArray();
        var named = contact.Name is { IsEmpty: false } ? null : others.FirstOrDefault(other => other.Name is { IsEmpty: false });
        var notes = all.Select(other => other.Note?.Trim()).Where(note => !string.IsNullOrEmpty(note)).Distinct(StringComparer.Ordinal).ToArray();
        return new()
        {
            DisplayName = named?.DisplayName,
            Name = named is null ? null : new(named.Name),
            Emails = Join(contact.Emails, others.SelectMany(other => other.Emails), email => email.Address.ToLowerInvariant(), email => email with { IsPreferred = false }),
            Phones = Join(contact.Phones, others.SelectMany(other => other.Phones), phone => string.Concat(phone.Number.Where(char.IsAsciiDigit)), phone => phone with { IsPreferred = false }),
            Addresses = Join(contact.Addresses, others.SelectMany(other => other.Addresses), address => SearchText.Fold($"{address.Street}|{address.PostalCode}|{address.City}|{address.Country}"), address => address with { IsPreferred = false }),
            WebAddresses = Join(contact.WebAddresses, others.SelectMany(other => other.WebAddresses), page => page.Address, page => page with { IsPreferred = false }),
            Birthday = contact.Birthday is null && others.Select(other => other.Birthday).FirstOrDefault(birthday => birthday is not null) is { } day ? new(day) : null,
            Organization = contact.Organization is null && others.Select(other => other.Organization).FirstOrDefault(organization => organization is not null) is { } company ? new(company) : null,
            JobTitle = string.IsNullOrEmpty(contact.JobTitle) && others.Select(other => other.JobTitle).FirstOrDefault(title => !string.IsNullOrEmpty(title)) is { } title ? new(title) : null,
            Note = notes.Length > (string.IsNullOrWhiteSpace(contact.Note) ? 0 : 1) ? new(string.Join("\n\n", notes)) : null,
            Photo = photo
        };
    }

    private static IEnumerable<string> KeysOf(ContactSummaryDto summary)
    {
        foreach (var email in summary.Emails)
        {
            yield return $"@{SearchText.Fold(email)}";
        }

        var name = SearchText.Fold(summary.DisplayName);
        if (name.Contains(' ', StringComparison.Ordinal) && !name.Contains('@', StringComparison.Ordinal))
        {
            yield return string.Join(' ', name.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
        }
    }

    /// <returns>Null if nothing is added.</returns>
    private static IReadOnlyList<T>? Join<T>(IReadOnlyList<T> own, IEnumerable<T> more, Func<T, string> keyOf, Func<T, T> take)
    {
        var known = own.Select(keyOf).ToHashSet(StringComparer.Ordinal);
        var added = more.Where(item => known.Add(keyOf(item))).Select(take).ToArray();
        return added.Length == 0 ? null : [.. own, .. added];
    }
}
