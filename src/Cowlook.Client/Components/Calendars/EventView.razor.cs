using System.Text.RegularExpressions;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>An event somebody can read but not change (specs/ui-05, section 8.8).</summary>
public sealed partial class EventView
{
    private static readonly string[] Answers = ["accepted", "tentative", "declined"];

    private ElementReference close;

    [Inject] private ICalendarService Service { get; set; } = default!;
    [Inject] private ICategoryService Categories { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public EventDetail Detail { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }
    [Parameter] public EventCallback Edited { get; set; }
    [Parameter] public EventCallback<string> Answered { get; set; }

    /// <summary>Somebody wants to ask the organiser for another time.</summary>
    [Parameter] public EventCallback Proposed { get; set; }

    private EventSummary Event => Detail.Summary;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await close.FocusAsync();
        }
    }

    /// <summary>Text and the web addresses in it. Nothing of a description ever becomes markup.</summary>
    private static IEnumerable<(string Text, string? Address)> Parts(string notes)
    {
        var position = 0;
        foreach (Match match in WebAddress().Matches(notes))
        {
            yield return (notes[position..match.Index], null);
            yield return (match.Value, Uri.TryCreate(match.Value, UriKind.Absolute, out var address) ? address.AbsoluteUri : null);
            position = match.Index + match.Length;
        }

        yield return (notes[position..], null);
    }

    [GeneratedRegex("""https?://[^\s<>"]+[^\s<>".,;:!?)\]]""", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 500)]
    private static partial Regex WebAddress();
}
