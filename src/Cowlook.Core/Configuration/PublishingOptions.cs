namespace Cowlook.Core.Configuration;

/// <summary>What can be read without signing in.</summary>
/// <param name="Calendars">Whether people may publish their calendars at a secret address.</param>
public sealed record PublishingOptions(bool Calendars);
