using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Runs a rule on the mail of one folder: says first how many messages that are, then shows how far it is, and can be stopped.</summary>
public sealed partial class RuleRunPanel : IDisposable
{
    private FolderSummary? source;
    private RuleMatches? matches;
    private string? problem;
    private bool isBusy, isRunning, isOver;
    private int done, question;
    private CancellationTokenSource? stop;
    private FolderSelect? select;
    private ElementReference close;
    private bool focusesClose;

    [Inject] private IRuleRunService Runner { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public Guid AccountId { get; set; }

    /// <summary>As it is saved.</summary>
    [Parameter, EditorRequired] public RuleEntry Rule { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }

    /// <summary>Rules are for the own mail, and what is in the trash has been dealt with.</summary>
    private IReadOnlyList<FolderSummary> Choices => [.. Mail.Folders.Where(folder => folder.AccountId == AccountId && !folder.IsShared && folder.Role != "trash")];

    private bool CanRun => !isBusy && source is not null && matches is { MessageIds.Count: > 0 } && RuleRunService.ActionsOf(Rule, source, Mail.Folders).Count > 0;

    private string Status => problem is not null ? Text[problem]
        : isOver ? Text.Format(done == matches!.MessageIds.Count ? "RuleRunDone" : "RuleRunStopped", done, matches.MessageIds.Count)
        : isRunning ? Text.Format("RuleRunProgress", done, matches!.MessageIds.Count)
        : isBusy ? Text["RuleRunLooking"]
        : matches is null ? ""
        : string.Join(' ', new[]
        {
            Text.Format(matches.Matched == 0 ? "RuleRunNone" : "RuleRunFound", matches.Matched, matches.Examined),
            matches.Matched > matches.MessageIds.Count ? Text.Format("RuleRunPart", matches.MessageIds.Count) : null,
            matches.Matched > 0 && source is not null && RuleRunService.ActionsOf(Rule, source, Mail.Folders).Count == 0 ? Text["RuleRunNothing"] : null,
            matches.IsComplete ? null : Text["RuleRunIncomplete"]
        }.OfType<string>());

    public void Dispose()
    {
        // Whoever leaves the page has not asked to stop halfway through a step, only not to begin another one.
        stop?.Cancel();
        stop?.Dispose();
        stop = null;
    }

    protected override Task OnInitializedAsync() => ChooseAsync(Choices.FirstOrDefault(folder => folder.Role == "inbox")?.Id);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && select is not null)
        {
            await select.FocusAsync();
        }
        else if (focusesClose)
        {
            focusesClose = false;
            await close.FocusAsync();
        }
    }

    private async Task ChooseAsync(Guid? folderId)
    {
        (source, matches, problem, isOver) = (Choices.FirstOrDefault(folder => folder.Id == folderId), null, null, false);
        if (source is null)
        {
            return;
        }

        isBusy = true;
        var turn = ++question;
        var (found, code) = await Runner.FindAsync(AccountId, Rule.Id!.Value, source.Id);
        if (turn == question)
        {
            (isBusy, matches, problem) = (false, found, code is null ? null : "RuleRunFailed");
        }
    }

    private async Task RunAsync()
    {
        (isBusy, isRunning, done) = (true, true, 0);
        stop = new();
        var code = await Runner.RunAsync(Rule, source!, matches!.MessageIds, Mail.Folders, count =>
        {
            done = count;
            StateHasChanged();
        }, stop.Token);
        (isBusy, isRunning, isOver, focusesClose) = (false, false, true, true);
        problem = code is null ? null : "RuleRunBroken";
    }
}
