namespace Cowlook.Core.Rendering;

/// <summary>A message to be sent, the same for every back end (D-93). There is no field for raw headers.</summary>
public sealed record OutgoingMessage
{
    public required OutgoingAddress From { get; init; }

    /// <summary>Only where the operator wants the real mailbox to be named (Q16).</summary>
    public OutgoingAddress? Sender { get; init; }

    public IReadOnlyList<OutgoingAddress> ReplyTo { get; init; } = [];

    public IReadOnlyList<OutgoingAddress> To { get; init; } = [];

    public IReadOnlyList<OutgoingAddress> Cc { get; init; } = [];

    /// <summary>Part of the envelope only. No header of the composed message names them.</summary>
    public IReadOnlyList<OutgoingAddress> Bcc { get; init; } = [];

    public required string Subject { get; init; }

    /// <summary>With or without angle brackets.</summary>
    public required string MessageId { get; init; }

    /// <summary>Written in UTC, so that no time zone is disclosed.</summary>
    public required DateTimeOffset Date { get; init; }

    public OutgoingImportance Importance { get; init; }

    /// <summary>A fragment or a document. It is sanitised again while composing.</summary>
    public string? HtmlBody { get; init; }

    /// <summary>Without it the text is derived from <see cref="HtmlBody"/>.</summary>
    public string? TextBody { get; init; }

    public IReadOnlyList<OutgoingAttachment> Attachments { get; init; } = [];

    public OutgoingCalendar? Calendar { get; init; }

    /// <summary>Asks the programs of the recipients for a receipt to <see cref="From"/>.</summary>
    public bool RequestsReceipt { get; init; }

    /// <summary>The Message-ID of the original. A malformed one is left out, because its sender chose it.</summary>
    public string? InReplyTo { get; init; }

    /// <summary>Oldest first. Malformed ones are left out.</summary>
    public IReadOnlyList<string> References { get; init; } = [];
}
