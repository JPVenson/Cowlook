namespace Cowlook.Client.Services;

/// <summary>Lets a page of the settings say that leaving it would lose something.</summary>
public sealed class SettingsGuard
{
    public bool IsDirty { get; set; }
}
