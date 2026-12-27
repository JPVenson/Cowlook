using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Common;

public sealed partial class ChoiceCard
{
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public string Name { get; set; } = string.Empty;
    [Parameter, EditorRequired] public string Value { get; set; } = string.Empty;
    [Parameter, EditorRequired] public string Label { get; set; } = string.Empty;
    [Parameter] public string Selected { get; set; } = string.Empty;
    [Parameter] public string Diagram { get; set; } = string.Empty;
    [Parameter] public EventCallback<string> Changed { get; set; }

    private Task ChangedValue(ChangeEventArgs args) => Changed.InvokeAsync(Value);
}
