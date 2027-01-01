namespace Cowlook.Core.Rules;

/// <summary>Automatic replies. All texts are kept while the reply is off.</summary>
public sealed record AutomaticReply
{
    public static AutomaticReply Off { get; } = new() { Mode = AutomaticReplyMode.Disabled };

    public required AutomaticReplyMode Mode { get; init; }

    /// <summary>Inclusive, null for "from now on". Counts only in mode <see cref="AutomaticReplyMode.Scheduled"/>.</summary>
    public DateTimeOffset? Start { get; init; }

    /// <summary>Exclusive, null for "until further notice".</summary>
    public DateTimeOffset? End { get; init; }

    /// <summary>Null leaves the subject to the mail server: "Auto: " and the subject of the message.</summary>
    public string? Subject { get; init; }

    public string? Text { get; init; }

    /// <summary>
    /// The same with formatting, or null for a reply in plain text. Whoever sets it has cleaned it and made <see cref="Text"/> from it.
    /// </summary>
    public string? Html { get; init; }

    public ReplyAudience ExternalAudience { get; init; }

    /// <summary>Another text for senders outside the account's own domains, or null for the same text.</summary>
    public string? ExternalText { get; init; }

    /// <summary><see cref="ExternalText"/> with formatting, as <see cref="Html"/>.</summary>
    public string? ExternalHtml { get; init; }

    /// <summary>Each sender gets at most one reply in this time.</summary>
    public int ReplyIntervalDays { get; init; } = 7;

    /// <summary>The filter on the mail server compares dates itself, so nothing has to run when a period starts or ends.</summary>
    public AutomaticReplyStatus GetStatus(DateTimeOffset now) => Mode switch
    {
        AutomaticReplyMode.Disabled => AutomaticReplyStatus.Off,
        AutomaticReplyMode.Scheduled when now < Start => AutomaticReplyStatus.Scheduled,
        AutomaticReplyMode.Scheduled when now >= End => AutomaticReplyStatus.Ended,
        _ => AutomaticReplyStatus.Active
    };
}
