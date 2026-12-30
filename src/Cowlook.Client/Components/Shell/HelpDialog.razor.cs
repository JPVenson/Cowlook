using System.Reflection;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Help;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Shell;

/// <summary>The guide for users, with a way from every setting it names to that setting.</summary>
public sealed partial class HelpDialog
{
    /// <summary>Of the client, which is what somebody looks at when they report something. A build of our own adds the beginning of its commit.</summary>
    private static readonly string Version = typeof(HelpDialog).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion is { } full
        ? full[..Math.Min(full.Length, full.IndexOf('+', StringComparison.Ordinal) is >= 0 and var plus ? plus + 8 : full.Length)] : "";

    private HelpChapter current = default!;
    private string query = "";
    private ElementReference search, content;

    [Inject] private ISessionService Session { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>The chapter to begin with.</summary>
    [Parameter, EditorRequired] public string Chapter { get; set; } = default!;

    [Parameter] public EventCallback Closed { get; set; }

    [Parameter] public EventCallback KeysWanted { get; set; }

    /// <summary>Raised with the name of a page of the settings.</summary>
    [Parameter] public EventCallback<string> SettingsWanted { get; set; }

    private HelpBook Book => HelpBooks.In(Text.Language);

    private bool IsSearching => !string.IsNullOrWhiteSpace(query);

    private IReadOnlyList<HelpChapter> Shown => IsSearching ? Book.Find(query) : [current];

    protected override void OnInitialized() => current = Book.Chapters.FirstOrDefault(chapter => chapter.Id == Chapter) ?? Book.Chapters[0];

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await search.FocusAsync();
        }
    }

    private bool IsOpen(HelpChapter chapter) => !IsSearching && chapter == current;

    private async Task OpenAsync(HelpChapter chapter)
    {
        (current, query) = (chapter, "");
        await content.FocusAsync();
    }

    /// <summary>Entries that follow each other are one list.</summary>
    private static List<List<HelpBlock>> Parts(HelpChapter chapter)
    {
        List<List<HelpBlock>> parts = [];
        foreach (var block in chapter.Blocks)
        {
            if (block.IsItem && parts is [.., [{ IsItem: true }, ..] list])
            {
                list.Add(block);
            }
            else
            {
                parts.Add([block]);
            }
        }

        return parts;
    }
}
