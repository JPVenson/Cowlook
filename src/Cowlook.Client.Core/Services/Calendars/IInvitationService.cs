using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Invitations, answers and cancellations in mail (specs/ui-05, section 10.3).</summary>
public interface IInvitationService
{
    event Action? Changed;

    /// <summary>What is known of the invitation in this message. The first call reads it.</summary>
    OpenInvitation Find(Guid messageId);

    Task ReloadAsync(Guid messageId);

    /// <param name="response"><c>accepted</c>, <c>tentative</c> or <c>declined</c>.</param>
    Task RespondAsync(Guid messageId, string response);

    /// <summary>Answers an invitation nobody has opened. That happens only if there is nothing about it the person had to see first.</summary>
    /// <returns>The card with the answer. Null if nothing was answered, because the card itself has more to say.</returns>
    Task<InvitationCard?> AnswerUnseenAsync(Guid messageId, string response);

    /// <param name="change"><c>add</c> or <c>update</c>.</param>
    Task ApplyAsync(Guid messageId, string change);

    /// <summary>Deletes the event the message is about.</summary>
    Task RemoveAsync(Guid messageId);
}
