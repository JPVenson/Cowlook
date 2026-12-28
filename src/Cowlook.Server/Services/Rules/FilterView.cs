using Cowlook.Core.Repositories;
using Cowlook.Core.Rules;

namespace Cowlook.Server.Services.Rules;

/// <summary>What the mail server said last about the filter of an account.</summary>
/// <param name="Version">What the store remembers of it.</param>
/// <param name="IsStale">The mail server did not answer when it was asked again.</param>
internal sealed record FilterView(
    FilterSnapshot Snapshot, RuleVersionDto Version, RuleCapabilities Rules, MailboxSettingsCapabilities Settings, bool IsStale = false)
{
    public string RulesEtag => Quote(Snapshot.Versions.Rules);

    public string AutomaticReplyEtag => Quote(Snapshot.Versions.AutomaticReply);

    public string ForwardingEtag => Quote(Snapshot.Versions.Forwarding);

    public bool HasPreviousVersion => Version.Previous is { WrittenByCowlook: true };

    /// <summary>Differs when a client would see other rules.</summary>
    /// <remarks>The revision counts only where the script is shown. Otherwise every change of a reply would look like one of the rules.</remarks>
    public string RulesSignature => string.Join('|',
    [
        Snapshot.Versions.Rules, $"{Snapshot.State}", Snapshot.State == FilterState.Managed ? "" : Snapshot.Revision, $"{HasPreviousVersion}",
        $"{Snapshot.PreviousScript?.Name} {Snapshot.PreviousScript?.Script?.Revision}",
        .. Snapshot.Warnings,
        .. Snapshot.RuleWarnings.Select(warning => $"{warning.RuleId.Value} {warning.Code}"),
        .. Snapshot.RedirectTargets.Select(target => target.Address)
    ]);

    /// <summary>Differs when a client would see another automatic reply or forwarding.</summary>
    public string SettingsSignature => $"{Snapshot.Versions.AutomaticReply}|{Snapshot.Versions.Forwarding}|{Snapshot.State}";

    private static string Quote(string version) => $"\"{version}\"";
}
