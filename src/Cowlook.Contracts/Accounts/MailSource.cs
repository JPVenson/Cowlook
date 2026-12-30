namespace Cowlook.Contracts;

/// <summary>Another mail server the administrator lets people fetch their old mail from.</summary>
public sealed record MailSource(int Id, string Name, string? Description);
