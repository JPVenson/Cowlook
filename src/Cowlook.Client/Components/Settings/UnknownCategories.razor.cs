using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Says which categories of a rule are not in the list of the person: deleted ones, and labels of other programs.</summary>
public sealed partial class UnknownCategories
{
    [Inject] private ICategoryService Categories { get; set; } = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    [Parameter, EditorRequired] public RuleEntry Rule { get; set; } = default!;

    /// <summary>Nobody has an empty list, so an empty one has not been loaded.</summary>
    private IEnumerable<string> Keywords => Categories.Items.Count == 0 ? []
        : Rule.Actions.Select(action => action.Category).OfType<string>().Where(keyword => keyword.Length > 0 && Categories.Find(keyword) is null);
}
