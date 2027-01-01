namespace Cowlook.Core.Sogo;

/// <summary>What somebody has set up in SOGo, read from its settings or from the script it makes of them.</summary>
public sealed record SogoSettings
{
    /// <summary>In the order in which they run.</summary>
    public IReadOnlyList<SogoFilter> Filters { get; init; } = [];

    public SogoReply? Reply { get; init; }

    public SogoForwarding? Forwarding { get; init; }

    /// <summary>Only the settings have them. A script knows nothing about writing.</summary>
    public IReadOnlyList<SogoSignature> Signatures { get; init; } = [];

    public bool SignsNew { get; init; } = true;

    public bool SignsReplies { get; init; } = true;
}
