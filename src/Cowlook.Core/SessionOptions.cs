using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Cowlook.Core;

public sealed record SessionOptions(TimeSpan IdleTimeout, TimeSpan AbsoluteTimeout)
{
    public static SessionOptions Read(IConfiguration? configuration)
    {
        var idle = Duration("IdleTimeout", TimeSpan.FromDays(7));
        var absolute = Duration("AbsoluteTimeout", TimeSpan.FromDays(30));
        if (idle > absolute)
        {
            throw new InvalidOperationException("CFG340 Cowlook:Session:IdleTimeout must not exceed Cowlook:Session:AbsoluteTimeout.");
        }

        return new(idle, absolute);

        TimeSpan Duration(string key, TimeSpan fallback)
        {
            var path = $"Cowlook:Session:{key}";
            if (configuration?[path] is not { } value)
            {
                return fallback;
            }

            if (!TimeSpan.TryParseExact(value, "c", CultureInfo.InvariantCulture, out var duration)
                || duration < TimeSpan.FromMinutes(5) || duration > TimeSpan.FromDays(30))
            {
                throw new InvalidOperationException($"CFG340 {path} must be a duration between 5 minutes and 30 days.");
            }

            return duration;
        }
    }
}
