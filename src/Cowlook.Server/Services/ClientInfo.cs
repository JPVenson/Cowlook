namespace Cowlook.Server.Services;

/// <summary>Where a sign-in came from, for the audit log.</summary>
public readonly record struct ClientInfo(string? Address, string? UserAgent);
