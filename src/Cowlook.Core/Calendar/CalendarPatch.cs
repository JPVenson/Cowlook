namespace Cowlook.Core.Calendar;

/// <summary>The properties of a calendar that change. A member that is null stays.</summary>
/// <param name="Color">In the form <c>#RRGGBB</c>.</param>
/// <param name="MakesBusy">Whether events here make the owner busy for others.</param>
public sealed record CalendarPatch(string? Name, string? Color, bool? MakesBusy = null);
