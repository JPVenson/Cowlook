namespace Cowlook.Server.Services.Groupware;

/// <summary>How an account stands with its calendar server, in the words of the API.</summary>
/// <param name="State">See <see cref="Contracts.CalendarAccountStatus"/>.</param>
/// <param name="CheckedAt">End of the last complete comparison.</param>
/// <param name="Problem">Why the last attempt failed.</param>
internal sealed record GroupwareActivity(string State, DateTimeOffset? CheckedAt = null, string? Problem = null)
{
    public static readonly GroupwareActivity Stopped = new("stopped");
}
