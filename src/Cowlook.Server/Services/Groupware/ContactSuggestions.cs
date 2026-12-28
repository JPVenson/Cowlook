using Cowlook.Core.Contacts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Groupware;

internal sealed class ContactSuggestions(IContactRepository contacts, IContactService details) : IContactSuggestions
{
    /// <summary>The store finds words anywhere in a contact, so more are read than are needed.</summary>
    private const int Candidates = 400;

    private static readonly char[] Separators = [' ', ',', '.', '-', '_', '+', '\'', '"', '(', ')', '@'];

    public async Task<IReadOnlyList<ContactSuggestion>> SuggestAsync(PrincipalScope scope, string text, int limit, CancellationToken cancellationToken)
    {
        if (SearchText.ToWords(text) is not { } words)
        {
            return [];
        }

        var typed = string.Join(' ', words);
        var books = (await contacts.ListBooksAsync(scope, cancellationToken)).ToDictionary(book => book.Id, book => book.Listed.Kind);
        var rows = await contacts.ListAsync(scope, books.Keys, words, kind: null, 0, Candidates, cancellationToken);
        var found = rows.SelectMany(row => (row.Summary.Kind == ContactKind.List ? [null] : row.Summary.Emails.Cast<string?>())
                .Select(address => (Row: row, Address: address, Rank: RankOf(row.Summary.DisplayName, address, words, typed))))
            .Where(item => item.Rank > 0)
            .OrderByDescending(item => item.Rank).ThenBy(item => books[item.Row.AddressBookId]).ThenBy(item => item.Row.Summary.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Address, StringComparer.OrdinalIgnoreCase)
            .DistinctBy(item => item.Address ?? item.Row.Id.Value.ToString(), StringComparer.OrdinalIgnoreCase).Take(limit).ToList();
        var result = new List<ContactSuggestion>();
        foreach (var (row, address, rank) in found)
        {
            var isList = row.Summary.Kind == ContactKind.List;
            result.Add(new(row.Id.Value, row.AccountId.Value, row.Summary.DisplayName, address,
                isList ? "list" : books[row.AddressBookId] == AddressBookKind.Directory ? "directory" : "contact", rank,
                !isList ? [] : [.. (await details.GetAsync(scope, row.Id.Value, cancellationToken)).Members.Where(member => member.Address is not null)
                    .Select(member => new ContactSuggestionMember(member.Name, member.Address!))]));
        }

        return result;
    }

    private static int RankOf(string name, string? address, IReadOnlyList<string> words, string typed)
    {
        var (foldedName, foldedAddress) = (SearchText.Fold(name), SearchText.Fold(address ?? ""));
        var at = foldedAddress.LastIndexOf('@');
        var parts = foldedName.Split(Separators, StringSplitOptions.RemoveEmptyEntries).Concat(foldedAddress[..Math.Max(at, 0)].Split(Separators, StringSplitOptions.RemoveEmptyEntries)).ToList();
        if (foldedName.StartsWith(typed, StringComparison.Ordinal))
        {
            return 3;
        }

        if (words.All(word => parts.Exists(part => part.StartsWith(word, StringComparison.Ordinal)) || foldedAddress.StartsWith(word, StringComparison.Ordinal)))
        {
            return 2;
        }

        return words.All(word => parts.Exists(part => part.StartsWith(word, StringComparison.Ordinal)) || foldedAddress[(at + 1)..].StartsWith(word, StringComparison.Ordinal)) ? 1 : 0;
    }
}
