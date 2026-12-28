using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>The invitation, answer or cancellation in a mail, above its text (specs/ui-05, section 10.3).</summary>
public sealed partial class InvitationPanel : IDisposable
{
    private static readonly string[] Answers = ["accepted", "tentative", "declined"];

    [Inject] private IInvitationService Invitations { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [Parameter, EditorRequired] public Guid MessageId { get; set; }

    /// <summary>The organiser has heard nothing of the answer, and somebody wants to write.</summary>
    [Parameter] public EventCallback Written { get; set; }

    private OpenInvitation Open { get; set; } = new();

    public void Dispose() => Invitations.Changed -= Refresh;

    protected override void OnInitialized() => Invitations.Changed += Refresh;

    protected override void OnParametersSet() => Open = Invitations.Find(MessageId);

    private void Refresh() => _ = InvokeAsync(() =>
    {
        Open = Invitations.Find(MessageId);
        StateHasChanged();
    });

    private async Task RemoveAsync(InvitationCard card)
    {
        // Nothing is claimed about mail that this calendar server does not send.
        var message = card is { InformsOrganizer: true, MyResponse: not "declined" } ? Text["Calendar.Remove.text"] : card.Title;
        if (await Shell.ConfirmAsync(Text["Calendar.Remove.title"], message, Text["Calendar.Remove"]))
        {
            await Invitations.RemoveAsync(MessageId);
        }
    }

    private bool Can(string action) => Open.Card?.Actions?.Contains(action) == true;

    private string StateOf(InvitationCard card)
    {
        var state = card switch
        {
            { State: "foreignSender" } => Text["Calendar.Invitation.foreign"],
            { Method: "cancel" } => Text.Say("Invitation.cancelled", NameOf(card.Organizer)),
            { Method: "reply", Attendee: { } attendee } => Text.Say($"Invitation.reply.{(attendee.Response is "accepted" or "declined" or "tentative" ? attendee.Response : "other")}", attendee.Name ?? attendee.Address),
            { Method: not ("request" or "reply") } => Text["Calendar.Invitation.other"],
            { State: "outdated" } => Text["Calendar.Invitation.outdated"],
            { State: "updated", Changes: { Count: > 0 } changes } => Text.Say("Invitation.updated", string.Join(", ", changes.Select(change => Text[$"Calendar.Change.{change}"]))),
            { IsInvited: false } => Text["Calendar.Invitation.notInvited"],
            { MyResponse: "accepted" or "tentative" or "declined" } => Text[$"Calendar.Invitation.my.{card.MyResponse}"],
            _ => Text["Calendar.Invitation.notAnswered"]
        };
        if (Open.WasApplied && card.State != "foreignSender")
        {
            state += $" {Text["Calendar.Invitation.applied"]}";
        }

        return Open.HasAnswered && !card.InformsOrganizer ? $"{state} {Text["Calendar.Invitation.notInformed"]}" : state;
    }

    private string NameOf(Person? person) => person is null ? Text["Calendar.Organiser"] : person.Name ?? person.Address;
}
