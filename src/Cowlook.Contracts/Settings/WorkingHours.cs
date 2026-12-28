namespace Cowlook.Contracts;

/// <summary>Wall-clock times as <c>HH:mm</c>.</summary>
public sealed record WorkingHours(string? Start = null, string? End = null);
