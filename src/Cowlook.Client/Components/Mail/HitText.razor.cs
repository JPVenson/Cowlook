using Cowlook.Client.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>A line of a message with the words of the search marked. It is always text and never markup of a sender.</summary>
public sealed partial class HitText
{
    [Parameter, EditorRequired] public string Line { get; set; } = "";
    [Parameter] public IReadOnlyList<string> Words { get; set; } = [];
}
