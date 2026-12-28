namespace Cowlook.Core.Calendar;

/// <param name="Name">The name the user sees.</param>
/// <param name="Color">In the form <c>#RRGGBB</c>.</param>
/// <param name="Contents">What the new collection takes. SOGo ignores it and always takes both.</param>
public sealed record NewCalendar(Guid Id, string Name, string? Color, CalendarContents Contents);
