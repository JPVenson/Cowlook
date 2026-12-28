using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Groupware;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Compose;

internal sealed class PeopleService(IPeopleRepository people, IContactSuggestions contacts) : IPeopleService
{
    private const int Limit = 8;

    /// <summary>A name or an address begins with the text. Below that only the domain does, which would bring up everybody of a company.</summary>
    private const int LowestRank = 2;

    /// <summary>Contacts come first, then people somebody has written to, then senders of received mail.</summary>
    public async Task<IReadOnlyList<MailAddress>> FindAsync(PrincipalScope scope, string text, CancellationToken cancellationToken)
    {
        if (text.Trim() is not { Length: > 0 and <= 100 } wanted)
        {
            return [];
        }

        // A distribution list has no address, and an address field can hold nothing else.
        var known = (await contacts.SuggestAsync(scope, wanted, Limit * 2, cancellationToken)).Where(contact => contact is { Address: not null, Rank: >= LowestRank })
            .Select(contact => new MailAddress(contact.Name, contact.Address!));
        return [.. known.Concat((await people.FindAsync(scope, wanted, Limit, cancellationToken)).ToAddresses())
            .DistinctBy(person => person.Address, StringComparer.OrdinalIgnoreCase).Take(Limit)];
    }

    public Task ForgetAsync(PrincipalScope scope, string address, CancellationToken cancellationToken) => people.ForgetAsync(scope, address, cancellationToken);
}
