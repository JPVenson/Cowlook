using Cowlook.Core.Providers;

namespace Cowlook.Core.Contacts;

/// <summary>Address books that several people of one server use.</summary>
/// <exception cref="ProviderException">The server failed or refused.</exception>
public interface IContactsSharing
{
    Task<IReadOnlyList<BookGrant>> ListGrantsAsync(string bookKey, CancellationToken cancellationToken);

    /// <summary>Gives somebody exactly these rights. It can be repeated.</summary>
    /// <param name="person">Null for everybody without an entry of their own. Servers do not check whether there is such a person.</param>
    Task SetGrantAsync(string bookKey, string? person, BookRights rights, CancellationToken cancellationToken);

    /// <summary>Removes the entry. What everybody may do applies again.</summary>
    Task RemoveGrantAsync(string bookKey, string person, CancellationToken cancellationToken);

    /// <summary>Looks whether somebody has a mailbox at this server.</summary>
    /// <returns>Their name, or null if there is nobody with this address.</returns>
    Task<string?> FindPersonAsync(string address, CancellationToken cancellationToken);

    /// <summary>The address books of a colleague that this account may see.</summary>
    Task<IReadOnlyList<RemoteAddressBook>> ListOfferedAsync(string owner, CancellationToken cancellationToken);

    /// <summary>Puts an address book of a colleague among those of this account. It can be repeated.</summary>
    /// <param name="offeredKey">Of <see cref="ListOfferedAsync"/>.</param>
    Task SubscribeAsync(string owner, string offeredKey, CancellationToken cancellationToken);

    /// <summary>Takes an address book of a colleague out of the list. Nothing in it changes.</summary>
    Task UnsubscribeAsync(string bookKey, CancellationToken cancellationToken);
}
