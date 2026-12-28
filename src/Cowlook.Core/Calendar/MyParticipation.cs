namespace Cowlook.Core.Calendar;

/// <summary>The part the user of an account has in a meeting.</summary>
/// <param name="Address">The invited address. An answer has to name exactly this one. Null unless the user is an attendee.</param>
public sealed record MyParticipation(ParticipationRole Role, ResponseStatus Response, string? Address)
{
    /// <param name="userAddresses">Every address the calendar server recognises as this user.</param>
    public static MyParticipation Of(CalendarItem item, IReadOnlyCollection<string> userAddresses)
    {
        bool IsMine(string address) => userAddresses.Contains(address, StringComparer.OrdinalIgnoreCase);
        if (item.Organizer is { } organizer && IsMine(organizer.Address))
        {
            return new(ParticipationRole.Organizer, ResponseStatus.Accepted, null);
        }

        return item.Attendees.FirstOrDefault(attendee => IsMine(attendee.Address)) is { } mine
            ? new(ParticipationRole.Attendee, mine.Response, mine.Address)
            : new(ParticipationRole.None, ResponseStatus.NeedsAction, null);
    }
}
