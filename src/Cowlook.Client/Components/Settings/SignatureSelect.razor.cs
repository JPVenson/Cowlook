using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Which signature messages begin with, for a whole account or for one sender.</summary>
public sealed partial class SignatureSelect
{
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public IReadOnlyList<Signature> Items { get; set; } = [];

    /// <summary>The id of a signature, <see cref="Signature.None"/>, or null for what <see cref="Usual"/> says.</summary>
    [Parameter] public Guid? Selected { get; set; }

    /// <summary>What applies if nothing is chosen. Without it there is nothing to fall back to, and nothing chosen is none.</summary>
    [Parameter] public string? Usual { get; set; }

    [Parameter] public bool IsReply { get; set; }
    [Parameter] public EventCallback<Guid?> Changed { get; set; }

    private Guid? Chosen => Selected == Signature.None || Items.Any(signature => signature.Id == Selected) ? Selected : Usual is null ? Signature.None : null;

    private Task ChooseAsync(ChangeEventArgs args) => Changed.InvokeAsync(Guid.TryParse(args.Value as string, out var id) ? id : null);
}
