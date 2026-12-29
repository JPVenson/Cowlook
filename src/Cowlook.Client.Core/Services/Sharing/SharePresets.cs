using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Sharing;

/// <summary>
/// The few answers most people need to "what may they do", in front of the many rights servers know. Everything else is
/// <see cref="Custom"/> and stays as it is until somebody chooses.
/// </summary>
public static class SharePresets
{
    public const string None = "none";
    public const string Custom = "custom";

    // Of calendars. Address books have two of them.
    public const string Busy = "busy";
    public const string Read = "read";
    public const string Edit = "edit";
    public const string EditAll = "editAll";

    // Of mail folders.
    public const string Reader = "reader";
    public const string Editor = "editor";
    public const string Full = "full";

    public static readonly IReadOnlyList<string> OfCalendars = [Busy, Read, Edit, EditAll];

    /// <summary>When somebody is busy says nothing about a list of tasks, and nobody marks a task as private here.</summary>
    public static readonly IReadOnlyList<string> OfLists = [Read, Edit];
    public static readonly IReadOnlyList<string> OfFolders = [Reader, Editor, Full];
    public static readonly IReadOnlyList<string> OfBooks = [Read, Edit];

    /// <summary>Private entries stay private: whoever may see the others learns only when they are.</summary>
    public static CalendarShareRequest ForCalendar(string person, string preset) => preset switch
    {
        None => new(person, ShareLevels.None, ShareLevels.None, ShareLevels.None),
        Busy => new(person, ShareLevels.Busy, ShareLevels.Busy, ShareLevels.Busy),
        Read => new(person, ShareLevels.Read, ShareLevels.Busy, ShareLevels.Busy),
        Edit => new(person, ShareLevels.Write, ShareLevels.Busy, ShareLevels.Busy, CanCreate: true, CanDelete: true),
        EditAll => new(person, ShareLevels.Write, ShareLevels.Write, ShareLevels.Write, CanCreate: true, CanDelete: true),
        _ => throw new ArgumentOutOfRangeException(nameof(preset))
    };

    public static CalendarShareRequest ToRequest(this CalendarShare share) =>
        new(share.Person, share.Normal, share.Private, share.Confidential, share.CanCreate, share.CanDelete);

    public static string Of(CalendarShare share) => OfCalendars.Prepend(None).FirstOrDefault(preset => ForCalendar(share.Person, preset) == share.ToRequest()) ?? Custom;

    public static AddressBookShareRequest ForBook(string person, string preset) => preset switch
    {
        None => new(person, CanRead: false),
        Read => new(person),
        Edit => new(person, CanRead: true, CanEdit: true, CanCreate: true, CanDelete: true),
        _ => throw new ArgumentOutOfRangeException(nameof(preset))
    };

    public static AddressBookShareRequest ToRequest(this AddressBookShare share) => new(share.Person, share.CanRead, share.CanEdit, share.CanCreate, share.CanDelete);

    public static string Of(AddressBookShare share) => OfBooks.Prepend(None).FirstOrDefault(preset => ForBook(share.Person, preset) == share.ToRequest()) ?? Custom;

    public static IReadOnlyList<string> ForFolder(string preset) => preset switch
    {
        Reader => FolderRightNames.Reader,
        Editor => FolderRightNames.Editor,
        Full => FolderRightNames.All,
        _ => throw new ArgumentOutOfRangeException(nameof(preset))
    };

    public static string Of(FolderShare share) => OfFolders.FirstOrDefault(preset => ForFolder(preset).ToHashSet().SetEquals(share.Rights)) ?? Custom;
}
