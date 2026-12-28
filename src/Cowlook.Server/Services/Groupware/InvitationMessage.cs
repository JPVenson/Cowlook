using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Model = Cowlook.Core.Calendar;

namespace Cowlook.Server.Services.Groupware;

/// <summary>The calendar part of a message, next to the event it is about.</summary>
/// <param name="CanAct">False in junk, trash, drafts and sent.</param>
/// <param name="Text">The part as it came.</param>
/// <param name="Item">The event, series or occurrence the message is about. Null if it cannot be read.</param>
/// <param name="Key">The occurrence, if the message is about one only.</param>
/// <param name="Stored">The event in the calendar.</param>
/// <param name="StoredItem">The same occurrence there.</param>
internal sealed record InvitationMessage(
    MessageDetail Message,
    AccountScope Account,
    GroupwareAccountDto Info,
    bool CanAct,
    string Text,
    string Method,
    Model.CalendarEvent? Item,
    string? Key,
    CalendarObjectDto? Stored,
    Model.CalendarEvent? StoredItem)
{
    /// <summary>The address under which the person is invited.</summary>
    public string? MyAddress => Item is null ? null : Model.MyParticipation.Of(Item, Info.UserAddresses).Address;

    public bool IsOrganizer => (StoredItem ?? Item) is { } item && Model.MyParticipation.Of(item, Info.UserAddresses).Role == Model.ParticipationRole.Organizer;

    /// <summary>
    /// The message claims to be written by the reader. Nobody gets an invitation of their own, but a stranger could list thousands of
    /// people in one, and the calendar server would write to all of them in the name of the reader.
    /// </summary>
    public bool ClaimsToBeMine => Item is { } item && Model.MyParticipation.Of(item, Info.UserAddresses).Role == Model.ParticipationRole.Organizer;

    /// <summary>The event in the calendar belongs to somebody else than the message says.</summary>
    public bool HasOtherOrganizer => StoredItem?.Organizer is { } known && !known.Address.Equals(Item?.Organizer?.Address, StringComparison.OrdinalIgnoreCase);

    /// <summary>What differs between the message and the calendar.</summary>
    public IReadOnlyList<string> Changes => Item is not { } item || StoredItem is not { } stored ? [] :
    [
        .. item.Start.CoarseInstant != stored.Start.CoarseInstant || item.End.CoarseInstant != stored.End.CoarseInstant ? ["time"] : Array.Empty<string>(),
        .. (item.Location ?? "") != (stored.Location ?? "") ? ["location"] : Array.Empty<string>(),
        .. item.Title != stored.Title ? ["title"] : Array.Empty<string>(),
        .. Key is null && !(item.Recurrence?.RuleTexts ?? []).SequenceEqual(stored.Recurrence?.RuleTexts ?? []) ? ["recurrence"] : Array.Empty<string>()
    ];

    public bool IsNewer => Item is { } item && StoredItem is { } stored && (item.Sequence > stored.Sequence
        || (item.Sequence == stored.Sequence && item.StampedAt > stored.StampedAt && Changes.Count != 0));

    public bool IsOlder => Item is { } item && StoredItem is { } stored && (item.Sequence < stored.Sequence
        || (item.Sequence == stored.Sequence && item.StampedAt < stored.StampedAt && Changes.Count != 0));

    /// <summary>For an answer or a suggestion: whose it is. Some programs name everybody in a suggestion, so the sender decides.</summary>
    public Model.Attendee? Replying => Method switch
    {
        "REPLY" => Item?.Attendees is [var attendee, ..] ? attendee : null,
        "COUNTER" => Item?.Attendees.FirstOrDefault(attendee => IsSender(attendee.Address, attendee.SentBy)),
        _ => null
    };

    /// <summary>Whether the sender is the attendee who answers, or the organiser who cancels.</summary>
    public bool ComesFromParticipant => Method is "REPLY" or "COUNTER"
        ? Replying is { } replying && IsSender(replying.Address, replying.SentBy)
            && StoredItem?.Attendees.Any(attendee => attendee.Address.Equals(replying.Address, StringComparison.OrdinalIgnoreCase)) == true
        : StoredItem?.Organizer is { } organizer && IsSender(organizer.Address, organizer.SentBy);

    /// <summary>An attendee asks the reader for a time that the meeting does not have yet.</summary>
    public bool SuggestsTime => Method == "COUNTER" && IsOrganizer && ComesFromParticipant && Changes.Contains("time") && Item!.Sequence >= StoredItem!.Sequence;

    private bool IsSender(string? address, string? sentBy) => Message.Summary.From?.Address is { } from
        && (from.Equals(address, StringComparison.OrdinalIgnoreCase) || from.Equals(sentBy, StringComparison.OrdinalIgnoreCase));
}
