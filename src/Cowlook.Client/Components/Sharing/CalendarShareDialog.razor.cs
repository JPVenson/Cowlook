using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Sharing;

/// <summary>Who else may use a calendar or a task list, which are the same at the server. Every change is made at once (specs/ui-05, section 11.8).</summary>
public sealed partial class CalendarShareDialog
{
    private string preset = SharePresets.Read;

    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Parameter, EditorRequired] public Guid CalendarId { get; set; }
    [Parameter, EditorRequired] public string Name { get; set; } = "";

    /// <summary>It is shown as a list of tasks.</summary>
    [Parameter] public bool IsList { get; set; }

    private string Title => Text.Format("Share.title", Name);

    private IReadOnlyList<string> Presets => IsList ? SharePresets.OfLists : SharePresets.OfCalendars;

    private string NameOfPreset(string preset) => Text[IsList && SharePresets.OfLists.Contains(preset) ? $"Share.list.{preset}" : $"Share.calendar.{preset}"];

    /// <summary>Opens the dialog in which the colleague adds it.</summary>
    private string Link => $"{Navigation.BaseUri}{(IsList ? "tasks" : "calendar")}?share={Uri.EscapeDataString(Session.MailboxAddress)}";

    protected override string PersonOf(CalendarShare share) => share.Person;

    protected override Task<SharingAnswer<IReadOnlyList<CalendarShare>>> ReadAsync() => ItemsOf(Sharing.ListAsync(CalendarId), list => list.Items);

    private static IEnumerable<(string Kind, string Level, Func<CalendarShareRequest, string, CalendarShareRequest> Change)> LevelsOf(CalendarShare share) =>
    [
        ("normal", share.Normal, (now, level) => now with { Normal = level }),
        ("private", share.Private, (now, level) => now with { Private = level }),
        ("confidential", share.Confidential, (now, level) => now with { Confidential = level })
    ];

    private string NameOf(CalendarShare share) => share.Kind == "everybody" ? Text["Share.everybody"] : share.Kind == "group" ? Text.Format("Share.group", share.Name ?? share.Person) : share.Name ?? share.Person;

    private Task AddAsync()
    {
        var choice = preset;
        return AddAsync(person => ShareAsync(SharePresets.ForCalendar(person, choice)));
    }

    private Task ChooseAsync(CalendarShare share, string? choice)
    {
        if (choice is null or SharePresets.Custom)
        {
            Opened = share.Person;
            return Task.CompletedTask;
        }

        return ChangeAsync(share, _ => SharePresets.ForCalendar(share.Person, choice));
    }

    private Task RemoveAsync(CalendarShare share) => RemoveAsync(share, person => ItemsOf(Sharing.UnshareAsync(CalendarId, person), list => list.Items));

    private Task ChangeAsync(CalendarShare share, Func<CalendarShareRequest, CalendarShareRequest> change) => ChangeAsync(share, known => ShareAsync(change(known.ToRequest())));

    private Task<SharingAnswer<IReadOnlyList<CalendarShare>>> ShareAsync(CalendarShareRequest request) => ItemsOf(Sharing.ShareAsync(CalendarId, request), list => list.Items);
}
