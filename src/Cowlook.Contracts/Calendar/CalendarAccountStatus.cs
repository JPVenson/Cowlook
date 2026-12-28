namespace Cowlook.Contracts;

/// <summary>How an account stands with its calendar server.</summary>
/// <param name="State">
/// <c>starting</c>: not asked yet. <c>loading</c>: the first reading is under way. <c>current</c>. <c>failed</c>: the last attempt
/// failed, and what is shown may be old. <c>stopped</c>: nobody is here.
/// </param>
/// <param name="CheckedAt">The last time the server was compared with the store.</param>
/// <param name="CanOpenShared">Calendars of colleagues can be added, and their busy times asked for.</param>
/// <param name="Problem">For <c>failed</c>, a constant of <see cref="ProblemCodes"/>.</param>
public sealed record CalendarAccountStatus(Guid AccountId, string State, bool CanCreateCalendars, DateTimeOffset? CheckedAt = null, string? Problem = null, bool CanOpenShared = false);
