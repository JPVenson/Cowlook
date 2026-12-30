using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>The invitation, answer or cancellation in a mail, above its text (specs/ui-05, section 10.3).</summary>
public sealed partial class InvitationPanel : IDisposable
{
    private static readonly string[] Answers = ["accepted", "tentative", "declined"];

    private bool isProposing;

    [Inject] private IInvitationService Invitations { get; set; } = default!;
    [Inject] private ICalendarService Calendar { get; set; } = default!;
    [Inject] private ISessionService Session { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [Parameter, EditorRequired] public Guid MessageId { get; set; }

    /// <summary>The organiser has heard nothing of the answer, and somebody wants to write.</summary>
    [Parameter] public EventCallback Written { get; set; }

    /// <summary>A message to the organiser with another time is ready to be written.</summary>
    [Parameter] public EventCallback<DraftSeed> Proposed { get; set; }

    /// <summary>The answer is in the calendar and with the organiser.</summary>
    [Parameter] public EventCallback Answered { get; set; }

    private OpenInvitation Open { get; set; } = new();

    public void Dispose() => Invitations.Changed -= Refresh;

    protected override void OnInitialized() => Invitations.Changed += Refresh;

    protected override void OnParametersSet() => Open = Invitations.Find(MessageId);

    private void Refresh() => _ = InvokeAsync(() =>
    {
        Open = Invitations.Find(MessageId);
        StateHasChanged();
    });

    private async Task AnswerAsync(string answer)
    {
        await Invitations.RespondAsync(MessageId, answer);
        if (Invitations.Find(MessageId) is { HasError: false, HasAnswered: true, Card.InformsOrganizer: true })
        {
            await Answered.InvokeAsync();
        }
    }

    private async Task RemoveAsync(InvitationCard card)
    {
        // Nothing is claimed about mail that this calendar server does not send.
        var message = card is { InformsOrganizer: true, MyResponse: not "declined" } ? Text["Calendar.Remove.text"] : card.Title;
        if (await Shell.ConfirmAsync(Text["Calendar.Remove.title"], message, Text["Calendar.Remove"]))
        {
            await Invitations.RemoveAsync(MessageId);
        }
    }

    private async Task ProposeAsync(InvitationCard card, (DateTime Start, DateTime End)? wanted)
    {
        isProposing = false;
        var now = (Start: CalendarItem.Parse(card.DisplayStart!), End: CalendarItem.Parse(card.DisplayEnd!));
        if (wanted is { } times && times != now)
        {
            await Proposed.InvokeAsync(Text.Proposal(card.Title, now, times, card.IsAllDay, Session.DisplayName, Calendar.Zone, new(card.Start!, card.End!, Calendar.Zone, InvitationMessageId: MessageId)));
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
            { Method: "counter", State: "updated", CurrentStart: { } start, CurrentEnd: { } end } => Text.Say("Invitation.suggested", card.Attendee?.Name ?? card.Attendee?.Address,
                Text.When(CalendarItem.Parse(start), CalendarItem.Parse(end), card.IsAllDay)),
            { Method: "counter", State: "current" } => Text["Calendar.Invitation.suggestedNow"],
            { Method: "counter", State: "outdated" } => Text["Calendar.Invitation.suggestedLate"],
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
