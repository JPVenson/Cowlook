using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Sharing;

/// <summary>Lets others read a calendar at a secret address, without an account here (specs/ui-05, section 11.9).</summary>
public sealed partial class PublishDialog : IAsyncDisposable
{
    private static readonly string[] Details = ["busy", "titles", "everything"];

    private CalendarPublication? publication;
    private string detail = "busy";
    private bool isBusy = true, hasFailed, isCopied;
    private ElementReference host, field;
    private ScriptModule? module;

    [Inject] private ICalendarService Service { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public CalendarSummary Calendar { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }

    private string Title => Text.Format("Calendar.Publish.title", Calendar.Name);

    public ValueTask DisposeAsync() => module?.DisposeAsync() ?? ValueTask.CompletedTask;

    protected override async Task OnInitializedAsync()
    {
        Take(await Service.GetPublicationAsync(Calendar.Id));
        detail = publication?.Detail ?? detail;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await host.FocusAsync();
        }
    }

    /// <summary>What is published already changes at once.</summary>
    private Task ChooseAsync(string choice)
    {
        detail = choice;
        return publication?.Address is null ? Task.CompletedTask : PublishAsync();
    }

    private async Task PublishAsync(bool isRenewed = false)
    {
        (isBusy, isCopied) = (true, false);
        Take(await Service.PublishAsync(Calendar.Id, new(detail, Text.Language, isRenewed)));
    }

    private async Task StopAsync()
    {
        isBusy = true;
        Take(await Service.WithdrawAsync(Calendar.Id) ? new(null, detail) : null);
    }

    private async Task CopyAsync()
    {
        module ??= new(Script, "./Components/Mail/MessageCard.razor.js");
        isCopied = await module.GetAsync("copy", false, publication!.Address);
        if (!isCopied)
        {
            await field.FocusAsync();
        }
    }

    private void Take(CalendarPublication? answer) => (publication, hasFailed, isBusy) = (answer ?? publication, answer is null, false);

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
