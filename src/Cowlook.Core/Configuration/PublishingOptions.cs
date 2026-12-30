namespace Cowlook.Core.Configuration;

/// <summary>What can be read without signing in.</summary>
/// <param name="Calendars">Whether people may publish their calendars at a secret address.</param>
/// <param name="Keys">Whether people may let everybody find their public key by their address.</param>
public sealed record PublishingOptions(bool Calendars, bool Keys);
