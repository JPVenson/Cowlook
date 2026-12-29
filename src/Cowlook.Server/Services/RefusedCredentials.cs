using System.Collections.Concurrent;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

/// <summary>
/// App passwords a mail server has refused. None of them is tried again before the broker has said that mailcow still knows it,
/// because every refusal brings cowlook closer to being banned (D-13). The password of an added account is not tried again at all, because
/// nobody but its owner can say whether it is still right. An access token is replaced a few times, because it can end before its time.
/// </summary>
internal sealed partial class RefusedCredentials(IBroker broker, MailServers servers, AccountTokens tokens, SystemScopeRunner runner, ILogger<RefusedCredentials> logger)
{
    private readonly ConcurrentDictionary<string, bool> _refused = new(StringComparer.Ordinal);

    public void Note(BackEndCredential credential) => _refused[credential.GrantId] = true;

    /// <summary>Whether the password may be tried. If mailcow has taken it away, the access of the account ends here.</summary>
    public async Task<bool> MayTryAsync(AccountScope account, BackEndCredential credential, CancellationToken cancellationToken)
    {
        var grantId = credential.GrantId;
        if (!_refused.ContainsKey(grantId))
        {
            return true;
        }

        if (credential.IsToken)
        {
            if (await tokens.DiscardAsync(account.AccountId, credential, cancellationToken) is { } ended)
            {
                await runner.RunAsync<IAccountLinkService>(new SystemScope(account), links => links.NoteRefusedAsync(account, ended, cancellationToken));
            }

            _refused.TryRemove(grantId, out _);
            return false;
        }

        if (credential.BackEndId != servers.Own.Id)
        {
            await runner.RunAsync<IAccountLinkService>(new SystemScope(account), links => links.NoteRefusedAsync(account, grantId, cancellationToken));
            _refused.TryRemove(grantId, out _);
            return false;
        }

        try
        {
            var check = await broker.CheckAsync(grantId, cancellationToken);
            if (check is { IsInOrder: false, EndReason: { } reason })
            {
                await runner.RunAsync<IAccessService>(new SystemScope(account), access => access.EndAsync(account, grantId, reason, cancellationToken));
            }

            if (check.IsInOrder == true || check.EndReason is not null)
            {
                _refused.TryRemove(grantId, out _);
            }

            return check.IsInOrder == true;
        }
        catch (BrokerUnavailableException exception)
        {
            LogUnavailable(exception.Message);
            return false;
        }
    }

    [LoggerMessage(523, LogLevel.Warning, "A refused app password could not be checked: {Reason}")]
    private partial void LogUnavailable(string reason);
}
