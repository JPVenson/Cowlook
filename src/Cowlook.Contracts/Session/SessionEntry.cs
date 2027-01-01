namespace Cowlook.Contracts;

/// <summary>One browser a person is signed in with.</summary>
/// <param name="Id">Names the session for ending it. Nobody can sign in with it.</param>
/// <param name="LastUsedAt">To the minute. An open application counts as use.</param>
/// <param name="IsCurrent">Whether this is the session that asks.</param>
/// <param name="Browser">One of <see cref="BrowserCodes"/>, or null if it is not known.</param>
/// <param name="System">One of <see cref="SystemCodes"/>, or null if it is not known.</param>
public sealed record SessionEntry(
    Guid Id, DateTimeOffset SignedInAt, DateTimeOffset LastUsedAt, bool IsCurrent, bool IsSharedComputer, string? Browser = null, string? System = null);
