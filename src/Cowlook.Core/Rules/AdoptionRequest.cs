namespace Cowlook.Core.Rules;

/// <summary>What has been made of the script of another program. It is written in one step with the switch of that script, so nothing runs twice and nothing in between is missing.</summary>
/// <param name="Rules">They come after those that are there, because the script did so too.</param>
/// <param name="AutomaticReply">Null leaves the one that is there.</param>
/// <param name="Forwarding">Null leaves the one that is there.</param>
/// <param name="IncludePrevious">Whether the script from before cowlook goes on running.</param>
public sealed record AdoptionRequest(IReadOnlyList<MailRule> Rules, AutomaticReply? AutomaticReply, MailForwarding? Forwarding, bool IncludePrevious)
{
    /// <summary>cowlook's last version from the store, as in <see cref="ActivationRequest.Fallback"/>.</summary>
    public StoredScript? Fallback { get; init; }
}
