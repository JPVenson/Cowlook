using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Common;

public sealed partial class Avatar
{
    private const int Swatches = 5;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public string Name { get; set; } = string.Empty;
    [Parameter, EditorRequired] public string Address { get; set; } = string.Empty;

    /// <summary>The same address always gets the same colour.</summary>
    private int Swatch => Address.Aggregate(0, (color, character) => (color * 3 + char.ToLowerInvariant(character)) % Swatches);
}
