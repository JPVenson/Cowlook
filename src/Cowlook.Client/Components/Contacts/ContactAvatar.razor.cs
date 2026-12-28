using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Contacts;

/// <summary>The picture of a contact, or what stands for it.</summary>
public sealed partial class ContactAvatar
{
    [Parameter, EditorRequired] public ContactSummary Contact { get; set; } = default!;
}
