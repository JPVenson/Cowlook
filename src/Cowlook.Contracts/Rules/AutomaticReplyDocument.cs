namespace Cowlook.Contracts;

/// <param name="State">A constant of <see cref="RuleStates"/>. It can be changed in <c>empty</c> and <c>managed</c> only.</param>
/// <param name="Mode"><c>disabled</c>, <c>alwaysEnabled</c> or <c>scheduled</c>.</param>
/// <param name="Start">Null for "from now on".</param>
/// <param name="End">Null for "until further notice".</param>
/// <param name="Subject">Null leaves it to the mail server: "Auto: " and the subject of the message.</param>
/// <param name="ExternalAudience"><c>all</c>, or <c>none</c> if only the own organisation gets a reply.</param>
/// <param name="ExternalText">Another text for everybody outside, or null for the same one.</param>
/// <param name="Html">The text with formatting. Null for a reply in plain text. Otherwise <paramref name="Text"/> says the same without it.</param>
/// <param name="ExternalHtml"><paramref name="ExternalText"/> with formatting, as <paramref name="Html"/>.</param>
/// <param name="Status"><c>off</c>, <c>scheduled</c>, <c>active</c> or <c>ended</c>.</param>
/// <param name="CanSchedule">Whether the mail server can compare dates.</param>
/// <param name="CanTellOutsiders">Whether the mail server can tell who is outside.</param>
public sealed record AutomaticReplyDocument(
    Guid AccountId,
    string Etag,
    string State,
    string Mode,
    DateTimeOffset? Start,
    DateTimeOffset? End,
    string? Subject,
    string? Text,
    string ExternalAudience,
    string? ExternalText,
    int ReplyIntervalDays,
    string Status,
    bool IsSupported,
    bool CanSchedule,
    bool CanTellOutsiders,
    string? Html = null,
    string? ExternalHtml = null);
