using Cowlook.Client.Components.Mail;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>Asks who should go to a meeting instead (specs/ui-05, section 8.5a).</summary>
public sealed partial class DelegateDialog
{
    private IReadOnlyList<MailAddress> people = [];
    private RecipientField field = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public string Subject { get; set; } = "";

    /// <summary>With the person, or null if somebody changed their mind.</summary>
    [Parameter] public EventCallback<MailAddress?> Answered { get; set; }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await field.FocusAsync();
        }
    }

    private async Task ConfirmAsync()
    {
        await field.CommitAsync();
        if (people is [var person])
        {
            await Answered.InvokeAsync(person);
        }
        else
        {
            await field.FocusAsync();
        }
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Answered.InvokeAsync(null) : Task.CompletedTask;
}
