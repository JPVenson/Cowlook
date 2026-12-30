using Cowlook.Core.Broker;
using Cowlook.Providers.Mailcow.Api;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>
/// The temporary addresses of one mailbox (architecture/02, section 5.6). An administrator's key may change those of everybody, so every step here
/// looks first whose address it is.
/// </summary>
internal sealed class TemporaryAddressDesk(IMailcowApi api)
{
    /// <summary>mailcow has no limit of its own.</summary>
    private const int Most = 100;
    private const int LongestTerm = 3650;

    public async Task<IReadOnlyList<TemporaryAddress>> ListAsync(string mailbox, CancellationToken cancellationToken) =>
        [.. (await api.ListTemporaryAddressesAsync(mailbox, cancellationToken)).OrderByDescending(address => address.CreatedAt).ThenBy(address => address.Address, StringComparer.Ordinal)];

    /// <returns>All of them with the new one, or null if there are too many already.</returns>
    public async Task<IReadOnlyList<TemporaryAddress>?> AddAsync(string mailbox, TemporaryAddressTerm term, CancellationToken cancellationToken)
    {
        if ((await api.ListTemporaryAddressesAsync(mailbox, cancellationToken)).Count >= Most)
        {
            return null;
        }

        await api.AddTemporaryAddressAsync(mailbox, Check(term), cancellationToken);
        return await ListAsync(mailbox, cancellationToken);
    }

    /// <returns>False if the mailbox has no such address.</returns>
    public async Task<bool> ChangeAsync(string mailbox, string address, TemporaryAddressTerm term, CancellationToken cancellationToken)
    {
        if (await FindAsync(mailbox, address, cancellationToken) is not { } found)
        {
            return false;
        }

        await api.ChangeTemporaryAddressAsync(found, Check(term), cancellationToken);
        return true;
    }

    /// <returns>False if the mailbox has no such address.</returns>
    public async Task<bool> DeleteAsync(string mailbox, string address, CancellationToken cancellationToken)
    {
        if (await FindAsync(mailbox, address, cancellationToken) is not { } found)
        {
            return false;
        }

        await api.DeleteTemporaryAddressAsync(found, cancellationToken);
        return true;
    }

    private static TemporaryAddressTerm Check(TemporaryAddressTerm term) => term with { Days = term.Days is { } days ? Math.Clamp(days, 1, LongestTerm) : null };

    private async Task<string?> FindAsync(string mailbox, string address, CancellationToken cancellationToken) =>
        (await api.ListTemporaryAddressesAsync(mailbox, cancellationToken)).FirstOrDefault(known => known.Address.Equals(address, StringComparison.OrdinalIgnoreCase))?.Address;
}
