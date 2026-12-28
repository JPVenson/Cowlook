using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>The text of a filter of another program. It is read when somebody wants to see it.</summary>
public sealed partial class ScriptDetails
{
    private RuleScript? script;
    private bool isRead;

    [Inject] private IFilterService Filters { get; set; } = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    [Parameter, EditorRequired] public string Name { get; set; } = "";

    /// <summary>The filters from before cowlook, instead of the active ones.</summary>
    [Parameter] public bool IsPrevious { get; set; }

    private async Task LoadAsync()
    {
        if (!isRead)
        {
            script = await Filters.GetScriptAsync(IsPrevious);
            isRead = true;
        }
    }
}
