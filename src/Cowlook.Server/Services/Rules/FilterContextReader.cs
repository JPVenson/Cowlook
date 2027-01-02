using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Core.Rules;

namespace Cowlook.Server.Services.Rules;

/// <summary>Collects what a filter depends on besides the rules: folders, own addresses and the operator's policy.</summary>
internal sealed partial class FilterContextReader(
    IFolderRepository folders, IAppPasswordRepository passwords, IBroker broker, MailServers servers, TimeProvider clock,
    ILogger<FilterContextReader> logger)
{
    private static readonly TimeSpan AddressesAge = TimeSpan.FromMinutes(10);

    public async Task<FilterContext> ReadAsync(AccountDto account, AccountFilter filter, CancellationToken cancellationToken)
    {
        await ReadAddressesAsync(account, filter, cancellationToken);
        var all = await folders.ListAsync(new(account.PrincipalId), [account.Id], cancellationToken);
        var trash = all.FirstOrDefault(folder => folder.Role == FolderRoles.Trash);
        return new()
        {
            // A folder in the trash counts as deleted. Otherwise mail would follow it there and be thrown away with it.
            Folders = all.Where(folder => folder.IsSelectable && MayDeliver(folder)
                    && (trash is null || !folder.Path.StartsWith($"{trash.Path}/", StringComparison.Ordinal)))
                .ToDictionary(folder => folder.Id, folder => folder.Path),
            TrashFolder = trash?.Id,
            JunkFolder = all.FirstOrDefault(folder => folder.Role == FolderRoles.Junk)?.Id,
            OwnAddresses = filter.Addresses ?? new([account.Address], []),
            MailboxAddress = account.Address,
            Sender = new(account.Address, account.DisplayName ?? filter.DisplayName),
            RedirectPolicy = new(servers.Find(account.BackEndId)?.Filters.AllowedRedirectDomains)
        };
    }

    /// <summary>A filter needs a right of its own. Without it the message stays in the inbox, and nobody hears of it.</summary>
    public static bool MayDeliver(FolderDto folder) => folder.Rights?.HasFlag(FolderRights.Post) != false;

    /// <summary>Only addresses that deliver to the mailbox. The permission to send as somebody else is none of them.</summary>
    private static OwnAddresses ToOwnAddresses(AccountDto account, MailboxDetails details, string? delimiter) => new(
        [.. details.Senders.Where(sender => sender.Source != "acl" && !sender.Pattern.Contains('*', StringComparison.Ordinal))
            .Select(sender => sender.Pattern).Append(account.Address).Distinct(StringComparer.OrdinalIgnoreCase)],
        [.. details.Senders.Where(sender => sender.Source == "catchAll" && sender.Pattern.StartsWith("*@", StringComparison.Ordinal))
            .Select(sender => sender.Pattern[2..])],
        delimiter);

    private async Task ReadAddressesAsync(AccountDto account, AccountFilter filter, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (account.BackEndId != servers.Own.Id)
        {
            // Nobody but the person knows the other addresses of a mailbox elsewhere.
            filter.Addresses ??= new([account.Address], [], null);
            return;
        }

        if ((filter.Addresses is not null && now - filter.AddressesReadAt < AddressesAge)
            || await passwords.FindAsync(account.Scope, cancellationToken) is not { } password)
        {
            return;
        }

        try
        {
            var details = await broker.GetMailboxAsync(password.GrantId, cancellationToken);
            (filter.Addresses, filter.DisplayName) = (ToOwnAddresses(account, details, servers.Own.IsMailcow ? "+" : null), details.DisplayName);
            filter.AddressesReadAt = now;
        }
        catch (BrokerUnavailableException exception)
        {
            // What was known before stays. A script written without the aliases is completed by a later look.
            LogUnknownAddresses(account.Id.Value, exception.Message);
        }
    }

    [LoggerMessage(820, LogLevel.Warning, "The addresses of account {AccountId} are not known: {Reason}", EventName = "FilterAddressesUnknown")]
    private partial void LogUnknownAddresses(Guid accountId, string reason);
}
