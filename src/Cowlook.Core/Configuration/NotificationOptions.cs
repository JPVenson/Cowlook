namespace Cowlook.Core.Configuration;

/// <summary>Notices that reach somebody while no tab of cowlook is open.</summary>
/// <param name="IsPushEnabled">Whether people may ask for them. They travel through the push service of the browser's maker.</param>
public sealed record NotificationOptions(bool IsPushEnabled);
