namespace Cowlook.Core.Repositories;

/// <summary>How the last attempts to read a calendar source went.</summary>
/// <param name="ReadAt">The last time it worked.</param>
/// <param name="TriedAt">The last time somebody tried.</param>
/// <param name="NextAt">Not before that.</param>
/// <param name="Failures">In a row.</param>
/// <param name="Problem">A problem code of the API, or null while everything is well.</param>
public sealed record CalendarSourceStateDto(DateTimeOffset? ReadAt, DateTimeOffset? TriedAt, DateTimeOffset NextAt, int Failures = 0, string? Problem = null);
