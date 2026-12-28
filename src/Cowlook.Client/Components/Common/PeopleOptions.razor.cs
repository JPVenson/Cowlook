using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Common;

/// <summary>The list below a field for addresses. The field keeps the focus and says with ARIA which line is meant.</summary>
public sealed partial class PeopleOptions
{
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Tells the fields of a page apart.</summary>
    [Parameter, EditorRequired] public string Name { get; set; } = "";
    [Parameter, EditorRequired] public PeopleSuggestions Suggestions { get; set; } = default!;
    [Parameter] public EventCallback<PeopleChoice> Taken { get; set; }

    public static string ListIdOf(string name) => $"cl-{name}-list";

    /// <summary>For <c>aria-activedescendant</c> of the field.</summary>
    public static string? ActiveIdOf(string name, PeopleSuggestions suggestions) => suggestions.Chosen is null ? null : $"cl-{name}-{suggestions.Highlighted}";
}
