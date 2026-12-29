using Cowlook.Client.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Common;

/// <summary>
/// Stands above the first entry of each mailbox in a list that is ordered by mailboxes. Whoever has entries of one mailbox only does not
/// see it.
/// </summary>
public sealed partial class AccountHeading
{
    [Inject] private IAccountService Accounts { get; set; } = default!;

    /// <summary>The mailbox of each entry of the list.</summary>
    [Parameter, EditorRequired] public IEnumerable<Guid> Of { get; set; } = [];

    /// <summary>The entry that comes next.</summary>
    [Parameter, EditorRequired] public int Index { get; set; }

    /// <summary>Somebody wants another entry in this mailbox. Without it there is no button.</summary>
    [Parameter] public EventCallback<Guid> Added { get; set; }
    [Parameter] public string? AddLabel { get; set; }
    [Parameter] public string? Command { get; set; }

    private Guid AccountId => Of.ElementAt(Index);

    private string? Address => (Index == 0 || Of.ElementAt(Index - 1) != AccountId) && Of.Any(other => other != AccountId) ? Accounts.Find(AccountId)?.Address : null;
}
