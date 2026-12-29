namespace Cowlook.Core.Calendar;

/// <summary>A file that lies inside of an event.</summary>
public sealed record AttachedFile(string? Name, byte[] Content);
