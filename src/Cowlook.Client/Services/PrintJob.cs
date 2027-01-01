using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Contracts;

namespace Cowlook.Client.Services;

/// <summary>Everything the calendar on paper is made of.</summary>
/// <param name="Person">Whose calendar it is, for the head of each sheet.</param>
/// <param name="Calendars">Those whose events are printed, with the names people see.</param>
/// <param name="IsFiltered">Something may be missing, which the paper says.</param>
internal sealed record PrintJob(
    PrintOptions Options, IReadOnlyList<PrintPage> Pages, IReadOnlyList<CalendarItem> Items, string Person, IReadOnlyList<CalendarSummary> Calendars, CalendarPreferences Preferences, bool IsFiltered = false);
