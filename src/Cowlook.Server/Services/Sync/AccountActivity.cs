using Cowlook.Contracts;

namespace Cowlook.Server.Services.Sync;

/// <summary>What an account is doing, in the words of the API.</summary>
/// <param name="Sync">State of <see cref="SyncSummary"/>.</param>
/// <param name="Connection">State of <see cref="ConnectionSummary"/>.</param>
/// <param name="Reason">Why it cannot connect, or null.</param>
public sealed record AccountActivity(string Sync, string Connection = "active", string? Reason = null, DateTimeOffset? Since = null)
{
    public static readonly AccountActivity Stopped = new("stopped");
}
