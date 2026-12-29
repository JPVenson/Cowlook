using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Common;

/// <summary>Which mailbox a page is about. Whoever has only one does not see it.</summary>
public sealed partial class AccountSelect
{
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public IReadOnlyList<AccountSummary> Items { get; set; } = [];
    [Parameter, EditorRequired] public Guid Selected { get; set; }
    [Parameter] public EventCallback<Guid> Changed { get; set; }
}
