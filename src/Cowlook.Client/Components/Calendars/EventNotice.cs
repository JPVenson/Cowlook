namespace Cowlook.Client.Components.Calendars;

/// <summary>Something that went wrong and stays until somebody has seen it.</summary>
/// <param name="ActionLabel">What can be done about it, or null.</param>
public sealed record EventNotice(string Message, string? ActionLabel = null, Func<Task>? Run = null);
