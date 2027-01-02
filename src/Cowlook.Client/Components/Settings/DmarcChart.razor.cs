using System.Globalization;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Settings;

/// <summary>How many messages passed the check on each day, and how many did not. The same numbers are below it as a table.</summary>
public sealed partial class DmarcChart
{
    private int? active;
    private long top = 2;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>At least one.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<DmarcSpan> Spans { get; set; } = [];

    private bool IsWeekly => Spans[0].Days > 1;

    protected override void OnParametersSet() => top = ChartScale.TopFor(Spans.Max(span => span.Passed + span.Failed));

    private string HeightOf(long count) => string.Create(CultureInfo.InvariantCulture, $"block-size: {100.0 * count / top:0.##}%");

    /// <summary>In the right half it is on the left side of its day, so that it never leaves the chart.</summary>
    private string PlaceOf(int index) => index * 2 < Spans.Count
        ? string.Create(CultureInfo.InvariantCulture, $"inset-inline-start: {100.0 * (index + 1) / Spans.Count:0.##}%")
        : string.Create(CultureInfo.InvariantCulture, $"inset-inline-end: {100.0 * (Spans.Count - index) / Spans.Count:0.##}%");

    private string Number(long value) => value.ToString("N0", Text.Culture);

    private string Begin(DmarcSpan span) => span.Begin.ToString("d MMM", Text.Culture);

    private string NameOf(DmarcSpan span) => span.Days == 1 ? span.Begin.ToString("ddd d MMM", Text.Culture) : $"{Begin(span)} – {span.Begin.AddDays(span.Days - 1).ToString("d MMM", Text.Culture)}";

    private void Move(KeyboardEventArgs args) => active = args.Key switch
    {
        "ArrowLeft" => Math.Max((active ?? Spans.Count) - 1, 0),
        "ArrowRight" => Math.Min((active ?? -1) + 1, Spans.Count - 1),
        _ => active
    };
}
