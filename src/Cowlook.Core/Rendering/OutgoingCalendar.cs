namespace Cowlook.Core.Rendering;

/// <summary>The calendar part of a message (RFC 6047). Calendar programs act on it, everybody else reads the text beside it.</summary>
/// <param name="Method">For example <c>COUNTER</c>.</param>
public sealed record OutgoingCalendar(string Method, string Text);
