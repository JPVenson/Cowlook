using System.Collections.Concurrent;
using Cowlook.Core.Broker;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

/// <summary>
/// App passwords a mail server has refused. None of them is tried again before the broker has said that mailcow still knows it,
/// because every refusal brings cowlook closer to being banned (D-13).
/// </summary>
internal sealed partial class RefusedCredentials(IBroker broker, SystemScopeRunner runner, ILogger<RefusedCredentials> logger)
{
    private readonly ConcurrentDictionary<string, bool> _refused = new(StringComparer.Ordinal);

    public void Note(string grantId) => _refused[grantId] = true;

    /// <summary>Whether the password may be tried. If mailcow has taken it away, the access of the account ends here.</summary>
    public async Task<bool> MayTryAsync(AccountScope account, string grantId, CancellationToken cancellationToken)
    {
        if (!_refused.ContainsKey(grantId))
        {
            return true;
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
