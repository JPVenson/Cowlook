namespace Cowlook.Contracts;

/// <summary>Whether others can read a calendar at a secret address, without signing in.</summary>
/// <param name="Address">Null if it is not published. Whoever has it can read.</param>
/// <param name="Detail">See <see cref="CalendarPublicationRequest.Detail"/>.</param>
/// <param name="ReadAt">When a program asked for it last, as exact as an hour.</param>
public sealed record CalendarPublication(string? Address, string Detail = "busy", DateTimeOffset? ReadAt = null);
