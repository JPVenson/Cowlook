using Cowlook.Contracts;

namespace Cowlook.Server.Services;

/// <param name="IsAccepted">False if the caller knew an older version. Nothing was changed then.</param>
/// <param name="Current">The document as it is now.</param>
public sealed record SettingsUpdate(bool IsAccepted, SettingsDocument Current);
