namespace Cowlook.Core.Calendar;

/// <param name="Address">A mail address. A value that is no <c>mailto:</c> address stays as it is.</param>
/// <param name="SentBy">Who answers for this person.</param>
public sealed record Attendee(
    string Address,
    string? Name,
    AttendeeRole Role,
    AttendeeKind Kind,
    ResponseStatus Response,
    bool IsResponseRequested,
    string? SentBy);
