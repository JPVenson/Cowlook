using Cowlook.Contracts;
using Cowlook.Core.Repositories;

namespace Cowlook.Core.Sessions;

/// <summary>Time limits of a session (D-104).</summary>
public sealed record SessionPolicy(TimeSpan IdleTimeout, TimeSpan AbsoluteTimeout)
{
    public const int MaxSessionsPerPrincipal = 20;

    public static readonly TimeSpan SharedComputerIdleTimeout = TimeSpan.FromHours(1);

    /// <summary>Activity is written at most this often, so that reading mail does not write on every request.</summary>
    public static readonly TimeSpan ActivityInterval = TimeSpan.FromMinutes(1);

    /// <returns>The limit the session has passed, or null while it is valid.</returns>
    public string? FindExpiry(SessionDto session, DateTimeOffset now)
    {
        if (now >= session.AbsoluteExpiresAt)
        {
            return SignInReasons.Absolute;
        }

        var idleTimeout = session.IsSharedComputer ? SharedComputerIdleTimeout : IdleTimeout;
        return now - session.LastActivityAt >= idleTimeout ? SignInReasons.Idle : null;
    }
}
