using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>
/// Changes the text of a calendar resource. Only the lines an edit touches change, apart from the time stamps and the
/// sequence number of the changed components. All methods are pure and throw <see cref="CalendarEditException"/> if the
/// content does not allow the edit. An edit that changes nothing returns the text it was given.
/// </summary>
public interface ICalendarObjectEditor
{
    string CreateEvent(EventDraft draft, EditContext context);

    /// <summary>Changes a single event or a whole series.</summary>
    string UpdateEvent(string raw, EventPatch patch, ExceptionHandling exceptions, EditContext context);

    /// <summary>Changes one occurrence. It becomes an exception of the series.</summary>
    string UpdateEventOccurrence(string raw, string occurrenceKey, EventPatch patch, EditContext context);

    /// <summary>
    /// "This and all following": ends the series before the occurrence and starts a new one with it. The exception of the
    /// chosen occurrence, if there is one, is given up in favour of the new series.
    /// </summary>
    SplitSeriesResult SplitEventSeries(
        string raw, string occurrenceKey, string newUid, EventPatch patch, ExceptionHandling exceptions, EditContext context);

    string CreateTask(TaskDraft draft, EditContext context);

    /// <summary>Changes a single task or a whole series.</summary>
    string UpdateTask(string raw, TaskPatch patch, ExceptionHandling exceptions, EditContext context);

    /// <summary>Changes one occurrence of a recurring task, for example when it is done.</summary>
    string UpdateTaskOccurrence(string raw, string occurrenceKey, TaskPatch patch, EditContext context);

    /// <returns>The new text, or null if nothing is left and the resource has to be deleted.</returns>
    string? DeleteOccurrence(string raw, string occurrenceKey, EditContext context);

    /// <summary>Deletes an occurrence and all following ones.</summary>
    /// <returns>The new text, or null if nothing is left and the resource has to be deleted.</returns>
    string? TruncateSeries(string raw, string occurrenceKey, EditContext context);

    /// <summary>
    /// Sets the answer of one attendee, of the user as well as of somebody who replied by mail. Every other line stays as
    /// the organiser wrote it.
    /// </summary>
    /// <param name="occurrenceKey">Null for a single event or the whole series with all its exceptions.</param>
    string SetResponse(string raw, string? occurrenceKey, string attendeeAddress, ResponseStatus response, EditContext context);

    /// <summary>Sends somebody else instead of an attendee (RFC 5546, 3.2.2.3). An answer of their own afterwards takes that back.</summary>
    /// <param name="occurrenceKey">Null for a single event or the whole series with all its exceptions.</param>
    string SendDelegate(string raw, string? occurrenceKey, string attendeeAddress, AttendeeDraft person, EditContext context);

    /// <summary>
    /// Makes the calendar part of a mail in which an attendee asks the organiser for another time (RFC 5546, COUNTER). It names the event
    /// and the version it answers, the new time, and nobody but the attendee.
    /// </summary>
    /// <param name="occurrenceKey">Null for a single event or a whole series.</param>
    string CreateProposal(string raw, string? occurrenceKey, string attendeeAddress, (EventTime Start, EventTime End) times, EditContext context);

    /// <summary>
    /// Takes over the occurrences that an organiser sent on their own, in place of what the series says about them. Their lines stay as
    /// they came, so the next message can be compared with them.
    /// </summary>
    /// <param name="message">A text with exceptions of the same series.</param>
    string MergeOccurrences(string raw, string message, EditContext context);

    /// <summary>
    /// Makes an event for a calendar from the calendar part of a mail: without its method, and without alarms that would write mail or
    /// start something in the name of the reader.
    /// </summary>
    /// <param name="keepsPeople">
    /// False for an event that is only a note to the reader. Organiser and attendees go, because a server may write to them.
    /// </param>
    string TakeFromMessage(string raw, bool keepsPeople);

    /// <summary>
    /// Makes a text somebody else may have: without the people, reminders, categories and notes of programs, and without a word on how private
    /// it is.
    /// </summary>
    /// <param name="occurrenceKey">The only occurrence that is passed on, as an event of its own, or null for everything.</param>
    /// <param name="detail">With <see cref="CopyDetail.Busy"/> the title becomes <paramref name="busy"/>.</param>
    /// <param name="uid">Another name for the event, or null to keep its own.</param>
    string CreateCopy(string raw, string? occurrenceKey, EditContext context, CopyDetail detail = CopyDetail.Everything, string busy = "", string? uid = null);

    /// <summary>
    /// For a server that tells attendees itself, but only of one change per write: SOGo passes on the last occurrence that differs and
    /// forgets a new time of the series. A second write in which the series alone differs makes it hand over everything.
    /// </summary>
    /// <param name="before">The text before the first write.</param>
    /// <param name="stored">The text the server has now.</param>
    /// <returns>
    /// The same with a priority of 0, which means "none", or without it. Null if the first write was enough, or if the user does not
    /// organise a meeting there.
    /// </returns>
    string? RepeatSeries(string before, string stored, EditContext context);

    /// <summary>
    /// Turns floating times into times of the given zone. SOGo needs this, because it would store them as UTC.
    /// </summary>
    string ResolveFloatingTimes(string raw, DateTimeZone zone);
}
