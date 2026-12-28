using Cowlook.Core.Calendar;
using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>Calendars that a person has added from somewhere else.</summary>
/// <param name="Name">Of the calendar, or of the server.</param>
/// <param name="Host">The part of the address that may be shown. The rest can contain a secret.</param>
/// <param name="UserName">Null for a calendar from the web.</param>
/// <param name="ProtectedAccess">Address, user name and password, encrypted.</param>
public sealed record CalendarSourceDto(
    Guid Id,
    AccountScope Account,
    CalendarSourceKind Kind,
    string Name,
    string Host,
    string? UserName,
    byte[] ProtectedAccess,
    CalendarSourceStateDto State);
