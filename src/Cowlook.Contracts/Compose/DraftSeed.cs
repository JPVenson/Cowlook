using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>What to begin with.</summary>
/// <param name="Mode">One of <c>new</c>, <c>reply</c>, <c>replyAll</c>, <c>forward</c>, <c>asNew</c> (the same message once more), <c>open</c> (a message of the Drafts folder).</param>
/// <param name="MessageId">The message that is answered, forwarded, written once more or opened.</param>
/// <param name="To">Recipients of a new message, for example from a link.</param>
/// <param name="TimeZone">In which the date of a quoted message is written, for example <c>Europe/Berlin</c>.</param>
/// <param name="Language">Of the lines above a quoted message, for example <c>de</c>.</param>
/// <param name="Text">What a new message says at first, above the signature.</param>
/// <param name="Proposal">Asks the organiser of a meeting for another time. They become the recipient, and <c>To</c> is not used.</param>
/// <param name="AttachedMessageIds">Messages that go along as files. They count as forwarded once this one has left.</param>
/// <param name="Signs">Begin with a signature by the own key.</param>
/// <param name="IsPlainText">Begin without formatting. A draft that is there already stays as it is.</param>
/// <param name="AccountId">Of a new message, for somebody with several accounts. Null for that of the attached messages, or the one the person signs in with.</param>
/// <param name="EventId">An event that goes along as a file, without the people in it.</param>
/// <param name="OccurrenceKey">The only occurrence of it that is meant.</param>
public sealed record DraftSeed(
    [Required, AllowedValues("new", "reply", "replyAll", "forward", "asNew", "open")] string Mode,
    Guid? MessageId = null,
    [MaxItems(100)] IReadOnlyList<MailAddress>? To = null,
    [StringLength(998)] string? Subject = null,
    [StringLength(64)] string? TimeZone = null,
    [StringLength(10)] string? Language = null,
    bool IsPlainText = false,
    [StringLength(4000)] string? Text = null,
    TimeProposal? Proposal = null,
    [MaxItems(50)] IReadOnlyList<Guid>? AttachedMessageIds = null,
    bool Signs = false,
    Guid? AccountId = null,
    Guid? EventId = null,
    [StringLength(32)] string? OccurrenceKey = null);
