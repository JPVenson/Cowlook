namespace Cowlook.Contracts;

/// <summary>What the parts of the application remember by themselves (specs/ui-04, section 5.6).</summary>
public sealed record ViewState(CalendarViewState? Calendar = null, MailViewState? Mail = null);
