using Cowlook.Client.Core.Services.Sharing;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Sharing;

/// <summary>
/// Says below the title of an own list who else can see it (specs/ui-06, section 2.8). Servers can be set up so that everybody may read every new
/// list, and nobody would notice otherwise.
/// </summary>
public sealed partial class ListSharing
{
    private const int MostNames = 2;
    private IReadOnlyList<CalendarShare>? shares;
    private (Guid Id, int Version)? asked;

    [Inject] private ISharingService Sharing { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public Guid CalendarId { get; set; }

    /// <summary>Grows when somebody has changed who has access.</summary>
    [Parameter] public int Version { get; set; }

    private IReadOnlyList<CalendarShare> People => [.. shares?.Where(share => share.Kind != "everybody" && CanSee(share)) ?? []];

    private CalendarShare? Everybody => shares?.FirstOrDefault(share => share.Kind == "everybody");

    private bool IsForEverybody => Everybody is { } everybody && CanSee(everybody);

    /// <summary>Null until it is known, and if nobody can tell. An extra must not look like an error.</summary>
    private string? Summary => shares is null ? null : string.Join(" ", new[]
    {
        People.Count == 0 ? null : People.Count <= MostNames ? Text.Format("Share.list.people", string.Join(", ", People.Select(NameOf)))
            : Text.Format("Share.list.morePeople", string.Join(", ", People.Take(MostNames).Select(NameOf)), People.Count - MostNames),
        IsForEverybody ? Text[Everybody!.Normal == ShareLevels.Write ? "Share.list.everybodyWrites" : "Share.list.everybodyReads"] : People.Count == 0 ? Text["Share.list.nobody"] : null
    }.OfType<string>());

    protected override async Task OnParametersSetAsync()
    {
        if (asked == (CalendarId, Version))
        {
            return;
        }

        shares = asked?.Id == CalendarId ? shares : null;
        asked = (CalendarId, Version);
        var answer = await Sharing.ListAsync(CalendarId);
        if (asked == (CalendarId, Version))
        {
            shares = answer.Value?.Items;
        }
    }

    private static bool CanSee(CalendarShare share) => share.Normal is not (ShareLevels.None or ShareLevels.Busy) || share.CanCreate;

    private static string NameOf(CalendarShare share) => share.Name ?? share.Person;
}
