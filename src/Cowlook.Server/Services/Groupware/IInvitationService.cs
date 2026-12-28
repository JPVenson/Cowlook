using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Invitations, answers and cancellations that arrive by mail (architecture/09, section 10).</summary>
/// <exception cref="ResourceNotFoundException">The message does not exist, belongs to somebody else, or has no invitation.</exception>
public interface IInvitationService
{
    /// <summary>Reads what is in a message and compares it with the calendar. Nothing changes.</summary>
    Task<InvitationCard> GetAsync(PrincipalScope scope, Guid messageId, string zone, CancellationToken cancellationToken);

    /// <summary>Puts the event with the person's answer into the calendar. The calendar server tells the organiser.</summary>
    Task<InvitationCard> AnswerAsync(PrincipalScope scope, Guid messageId, InvitationAnswerRequest request, CancellationToken cancellationToken);

    /// <summary>Takes over what the message says without an answer. Doing it again changes nothing.</summary>
    Task<InvitationCard> ApplyAsync(PrincipalScope scope, Guid messageId, InvitationApplyRequest request, CancellationToken cancellationToken);

    /// <summary>Prepares the calendar part in which the person asks the organiser for another time. Nothing changes in the calendar.</summary>
    /// <exception cref="GroupwareRefusedException">The person is not invited, or organises the meeting.</exception>
    Task<PreparedProposal> ProposeAsync(PrincipalScope scope, TimeProposal proposal, CancellationToken cancellationToken);
}
