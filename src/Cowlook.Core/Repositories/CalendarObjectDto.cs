using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="Raw">The text as the server delivered it.</param>
/// <param name="Change">Counter value of the last change. It is the version clients know.</param>
public sealed record CalendarObjectDto(
    CalendarItemId Id,
    AccountId AccountId,
    CalendarId CalendarId,
    string RemoteKey,
    string? RemoteVersion,
    string Raw,
    string? Uid,
    bool IsTask,
    long Change);
