namespace Cowlook.Core.Rules;

/// <summary>Everything the mail server says about the filter of one mailbox, read at one moment.</summary>
public sealed record FilterSnapshot
{
    /// <summary>Revision of a mailbox without an active script.</summary>
    public const string NoScript = "none";

    /// <summary>Of the active script. Every write names the revision it is based on.</summary>
    public required string Revision { get; init; }

    public required FilterState State { get; init; }

    /// <summary>The script that filters mail now, whoever wrote it.</summary>
    public FilterScript? ActiveScript { get; init; }

    /// <summary>cowlook's own script, active or not.</summary>
    public FilterScript? CowlookScript { get; init; }

    public PreviousScript? PreviousScript { get; init; }

    /// <summary>cowlook's rules. They run only in state <see cref="FilterState.Managed"/>, and are empty where they are unknown.</summary>
    public required RuleSet Rules { get; init; }

    public required AutomaticReply AutomaticReply { get; init; }

    public required MailForwarding Forwarding { get; init; }

    /// <summary>One version per document, so that a changed rule does not invalidate an open automatic reply.</summary>
    public required DocumentVersions Versions { get; init; }

    public IReadOnlyList<RuleWarning> RuleWarnings { get; init; } = [];

    /// <summary>Codes of <see cref="FilterWarnings"/> that concern the whole filter.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>
    /// Targets of cowlook's active rules and forwarding. For scripts cowlook does not read, <see cref="ScriptFindings.Redirect"/>
    /// takes their place.
    /// </summary>
    public IReadOnlyList<RedirectTarget> RedirectTargets { get; init; } = [];

    /// <summary>After a write: the version it replaced, to be kept as the one previous version. Null when nothing was replaced.</summary>
    public StoredScript? ReplacedScript { get; init; }
}
