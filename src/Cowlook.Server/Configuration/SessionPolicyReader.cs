using System.Globalization;
using Cowlook.Core.Sessions;

namespace Cowlook.Server.Configuration;

internal static class SessionPolicyReader
{
    private static readonly TimeSpan Shortest = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Longest = TimeSpan.FromDays(30);

    public static SessionPolicy Read(IConfiguration configuration)
    {
        var policy = new SessionPolicy(
            ReadDuration(configuration, "Cowlook:Session:IdleTimeout", TimeSpan.FromDays(7)),
            ReadDuration(configuration, "Cowlook:Session:AbsoluteTimeout", TimeSpan.FromDays(30)));
        return policy.IdleTimeout <= policy.AbsoluteTimeout ? policy : throw new ConfigurationFinding(
            "CFG340 Cowlook:Session:IdleTimeout must not exceed Cowlook:Session:AbsoluteTimeout.");
    }

    private static TimeSpan ReadDuration(IConfiguration configuration, string key, TimeSpan fallback)
    {
        if (configuration[key] is not { } value)
        {
            return fallback;
        }

        return TimeSpan.TryParseExact(value, "c", CultureInfo.InvariantCulture, out var duration)
            && duration >= Shortest && duration <= Longest
                ? duration
                : throw new ConfigurationFinding($"CFG340 {key} must be a duration between 5 minutes and 30 days.");
    }
}
