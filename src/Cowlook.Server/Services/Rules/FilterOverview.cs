using Cowlook.Core.Rules;

namespace Cowlook.Server.Services.Rules;

/// <param name="Context">Folders and addresses, which a rule names.</param>
/// <param name="Capabilities">What a rule can be at this mail server.</param>
public sealed record FilterOverview(FilterSnapshot Snapshot, FilterContext Context, RuleCapabilities Capabilities)
{
    /// <summary>Differs as soon as the active script or the one from before cowlook has changed.</summary>
    public string Version => VersionOf(Snapshot);

    public static string VersionOf(FilterSnapshot snapshot) => $"{snapshot.Revision}.{snapshot.PreviousScript?.Script?.Revision ?? FilterSnapshot.NoScript}";
}
