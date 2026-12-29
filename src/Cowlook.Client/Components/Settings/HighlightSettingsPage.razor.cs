using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Colours for messages that have something in common (specs/ui-04, section 12.8). The first one that fits counts.</summary>
public sealed partial class HighlightSettingsPage : IDisposable
{
    private MessageHighlight? edited;
    private string from = "", subject = "", colour = "";
    private bool isOnlyToMe, isImportant, focusesFirst;
    private ElementReference firstField;

    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private SettingsGuard Guard { get; set; } = default!;

    private MessageHighlight Current => new(edited?.Id ?? Guid.Empty, colour, Clean(from), Clean(subject), isOnlyToMe, isImportant);

    public void Dispose()
    {
        Settings.Changed -= Refresh;
        Guard.IsDirty = false;
    }

    protected override void OnInitialized() => Settings.Changed += Refresh;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusesFirst)
        {
            focusesFirst = false;
            await firstField.FocusAsync();
        }
    }

    private static string? Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private string Describe(MessageHighlight highlight) => string.Join(" · ", new[]
    {
        highlight.From is { } sender ? $"{Text["Highlights.from"]}: {sender}" : null, highlight.Subject is { } words ? $"{Text["Highlights.subject"]}: {words}" : null,
        highlight.IsOnlyToMe ? Text["Highlights.onlyToMe"] : null, highlight.IsImportant ? Text["Highlights.important"] : null
    }.OfType<string>());

    private void Edit(MessageHighlight highlight) => (edited, from, subject, colour, isOnlyToMe, isImportant, focusesFirst) =
        (highlight, highlight.From ?? "", highlight.Subject ?? "", highlight.Color, highlight.IsOnlyToMe, highlight.IsImportant, true);

    private void Close() => (edited, Guard.IsDirty) = (null, false);

    private void Note() => Guard.IsDirty = true;

    private void Choose(string key)
    {
        colour = key;
        Note();
    }

    private async Task SaveAsync()
    {
        if (Current is not { IsComplete: true } changed)
        {
            return;
        }

        Close();
        await Settings.SetHighlightsAsync(Settings.Highlights.Any(other => other.Id == changed.Id) ? [.. Settings.Highlights.Select(other => other.Id == changed.Id ? changed : other)] : [.. Settings.Highlights, changed]);
    }

    private Task DeleteAsync(MessageHighlight highlight) => Settings.SetHighlightsAsync([.. Settings.Highlights.Where(other => other.Id != highlight.Id)]);

    private Task MoveAsync(int index, int offset)
    {
        var all = Settings.Highlights.ToList();
        (all[index], all[index + offset]) = (all[index + offset], all[index]);
        return Settings.SetHighlightsAsync(all);
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
