using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Common;

/// <summary>The picture somebody has in an address book, or else their initials.</summary>
public sealed partial class Avatar : IDisposable
{
    private const int Swatches = 5;

    [Inject] private IPhotoService Photos { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public string Name { get; set; } = string.Empty;
    [Parameter, EditorRequired] public string Address { get; set; } = string.Empty;

    /// <summary>False where somebody has just taken the picture away.</summary>
    [Parameter] public bool HasPhoto { get; set; } = true;

    /// <summary>The same address always gets the same colour.</summary>
    private int Swatch => Address.Aggregate(0, (color, character) => (color * 3 + char.ToLowerInvariant(character)) % Swatches);

    public void Dispose() => Photos.Changed -= Refresh;

    protected override void OnInitialized() => Photos.Changed += Refresh;

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
