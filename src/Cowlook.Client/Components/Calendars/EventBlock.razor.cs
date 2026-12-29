using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>One event as a card in a day, or as a bar or chip above or in a month (specs/ui-05, sections 5.8 and 5.9).</summary>
public sealed partial class EventBlock
{
    private string? swatch;
    private bool isChanged = true;
    private (CalendarItem, CalendarSummary?, string, string, string, bool, bool, bool, bool, MailText) drawn;

    [Inject] private ICategoryService Categories { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public CalendarItem Item { get; set; } = default!;
    [Parameter] public CalendarSummary? Calendar { get; set; }

    /// <summary><c>card</c>, <c>bar</c> or <c>chip</c>.</summary>
    [Parameter, EditorRequired] public string Shape { get; set; } = "card";

    /// <summary>Where it stands, as CSS.</summary>
    [Parameter] public string Place { get; set; } = "";

    /// <summary>An event is drawn once for each day or week it touches. This tells the pieces apart.</summary>
    [Parameter] public string Piece { get; set; } = "";
    [Parameter] public bool IsSelected { get; set; }
    [Parameter] public bool IsCutBefore { get; set; }
    [Parameter] public bool IsCutAfter { get; set; }

    /// <summary>The end is here, so it can be taken and moved.</summary>
    [Parameter] public bool HasEnd { get; set; }
    [Parameter, EditorRequired] public SurfaceActions Actions { get; set; } = default!;

    /// <summary>Finds this piece again, for the panel beside it.</summary>
    public string AnchorKey => $"{Item.Key}{Piece}";

    private string? ShowAs { get; set; }
    private string StateClasses { get; set; } = "";
    private string Style { get; set; } = "";

    /// <summary>The attribute is missing where nothing can be moved.</summary>
    private bool CanMove => Item.Event.CanEdit && !Item.IsPending;
    private bool ShowsTime => Shape == "chip" || (Shape == "bar" && !Item.Event.IsAllDay && !IsCutBefore);

    /// <summary>In a list there is room to name the calendar as well.</summary>
    private string? SecondLine => Shape == "row" ? string.Join(" · ", new[] { Item.Event.Location, Calendar?.Name }.Where(part => !string.IsNullOrEmpty(part))) : Item.Event.Location;
    private string Tooltip => string.Join("\n", new[] { Text.TitleOf(Item.Event), Text.When(Item), Item.Event.Location, string.Join(", ", Item.Event.Categories) }.Where(line => !string.IsNullOrEmpty(line)));

    /// <summary>Most of the time the calendar is drawn anew for one event among many.</summary>
    protected override bool ShouldRender() => isChanged;

    protected override void OnParametersSet()
    {
        var now = (Item, Calendar, Shape, Place, Piece, IsSelected, IsCutBefore, IsCutAfter, HasEnd, Text);
        isChanged = now != drawn;
        if (!isChanged)
        {
            return;
        }

        drawn = now;
        var color = Calendar?.Color ?? "#69797e";
        swatch = Swatch.Match(color);
        Style = swatch is null ? Place + Swatch.Style(color) : Place;
        var isOpen = Item.Event.MyResponse is "needsAction" or "tentative";
        var isOff = Item.Event.Status == "cancelled" || Item.Event.MyResponse == "declined";
        ShowAs = isOff || Item.Event.ShowAs == "free" ? "free" : Item.Event.ShowAs == "tentative" || isOpen ? "tentative" : "busy";
        StateClasses = string.Join(' ', new[]
        {
            isOpen ? "cl-event-open" : null,
            isOff ? "cl-event-off" : null,
            Item.IsPending ? "cl-event-pending" : null,
            IsSelected ? "cl-event-selected" : null,
            IsCutBefore ? "cl-cut-before" : null,
            IsCutAfter ? "cl-cut-after" : null
        }.Where(name => name is not null));
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key switch
    {
        "Enter" => Actions.Open.InvokeAsync(this),
        " " => Actions.Peek.InvokeAsync(this),
        _ => Actions.Key.InvokeAsync((this, args))
    };
}
