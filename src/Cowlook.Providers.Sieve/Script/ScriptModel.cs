using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Script;

/// <summary>
/// Everything cowlook's script is generated from. It is stored in the script itself, as comments, and is the only thing that
/// is ever read back.
/// </summary>
internal sealed record ScriptModel
{
    public SpamGuard? Guard { get; init; }

    public required OwnAddresses Own { get; init; }

    public required ScriptFolders Folders { get; init; }

    public required ScriptReply Reply { get; init; }

    public required MailForwarding Forwarding { get; init; }

    public required IReadOnlyList<MailRule> Rules { get; init; }

    /// <summary>Null when no script was active before cowlook's.</summary>
    public ScriptPrevious? Previous { get; init; }
}
