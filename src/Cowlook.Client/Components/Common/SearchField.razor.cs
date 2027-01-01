using Cowlook.Client.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Common;

/// <summary>The search in the head of the application, filled by the page that is shown.</summary>
/// <remarks>
/// It is a component of its own because the head keeps a section only as long as the page hands over the same content. In a page with
/// variables between its elements that is another one every time, and the field would lose the focus with every letter.
/// </remarks>
public sealed partial class SearchField : IDisposable
{
    private SearchDraft draft = default!;
    private ElementReference input;

    [Inject] private TimeProvider Clock { get; set; } = default!;

    [Parameter, EditorRequired] public string Label { get; set; } = "";

    /// <summary>What the page searches for. That is not always what stands in the field.</summary>
    [Parameter] public string Value { get; set; } = "";

    /// <summary>When somebody pauses or presses Enter, and not with every letter.</summary>
    [Parameter] public EventCallback<string> ValueChanged { get; set; }

    [Parameter] public bool IsDisabled { get; set; }

    /// <summary>Somebody has pressed Escape.</summary>
    [Parameter] public EventCallback Left { get; set; }

    public ValueTask FocusAsync() => input.FocusAsync();

    public void Dispose() => draft.Drop();

    protected override void OnInitialized() => draft = new(Clock);

    protected override void OnParametersSet() => draft.Follow(Value);

    private async Task TypeAsync(string? text)
    {
        if (await draft.TypeAsync(text ?? ""))
        {
            await ValueChanged.InvokeAsync(draft.Text);
        }
    }

    private Task HandleKeyAsync(KeyboardEventArgs args)
    {
        switch (args.Key)
        {
            case "Enter" when draft.HandOver():
                return ValueChanged.InvokeAsync(draft.Text);
            case "Escape":
                // The browser empties the field by itself, which is heard as typing.
                return Left.InvokeAsync();
            default:
                return Task.CompletedTask;
        }
    }
}
