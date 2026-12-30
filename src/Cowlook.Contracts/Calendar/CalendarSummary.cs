namespace Cowlook.Contracts;

/// <summary>A calendar, a task list, or both: SOGo keeps events and tasks in the same collection.</summary>
/// <param name="Name">As the person sees it.</param>
/// <param name="Color"><c>#RRGGBB</c>, never missing.</param>
/// <param name="Kind"><c>own</c>, <c>shared</c>, <c>subscription</c>, or <c>external</c> for one at another server.</param>
/// <param name="Access"><c>owner</c>, <c>write</c>, <c>read</c> or <c>freeBusy</c>.</param>
/// <param name="Owner">Address of the owner, if it is somebody else.</param>
/// <param name="SortOrder">Any number. To move a calendar, give it a value between those of its new neighbours.</param>
/// <param name="IsDefault">New events belong here. Exactly one calendar of a person has it, if any can be written.</param>
/// <param name="IsDefaultTaskList">New tasks belong here.</param>
/// <param name="CanWrite">Events and tasks can be created, changed and deleted.</param>
/// <param name="CanManage">The calendar can be deleted, and a new name is stored at the server.</param>
/// <param name="CanRemindByMail">The calendar server sends reminders by mail.</param>
/// <param name="MakesBusy">Whether others see that the owner is busy when there is an event here. Null where nobody can choose that.</param>
/// <param name="CanInvite">Meetings with attendees are possible.</param>
/// <param name="IsLoaded">False while its content is read for the first time.</param>
/// <param name="SourceId">Set if the person has added it from somewhere else. It is removed together with its source.</param>
/// <param name="CanShare">The person can decide who else may use it.</param>
/// <param name="CanLeave">It belongs to a colleague. Deleting it only takes it out of the list.</param>
/// <param name="CanPublish">Whether the operator lets people publish calendars, and this one is their own.</param>
/// <param name="IsPublished">Whether others can read it at a secret address.</param>
/// <param name="CanLink">Whether events can have links and an address to meet online.</param>
public sealed record CalendarSummary(
    Guid Id,
    Guid AccountId,
    string Name,
    string? Description,
    string Color,
    string Kind,
    string Access,
    string? Owner,
    bool HoldsEvents,
    bool HoldsTasks,
    bool IsVisible,
    double SortOrder,
    bool RemindersEnabled,
    bool IsDefault,
    bool IsDefaultTaskList,
    bool CanWrite,
    bool CanManage,
    bool CanInvite,
    CalendarScheduling Scheduling,
    bool IsLoaded,
    Guid? SourceId = null,
    bool CanShare = false,
    bool CanLeave = false,
    bool CanRemindByMail = false,
    bool CanLink = false,
    bool CanPublish = false,
    bool IsPublished = false,
    bool? MakesBusy = null);
