using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Compose;

/// <summary>Tells senders that their message was opened, if they have asked for it and the person agrees (specs/ui-03, 10.2).</summary>
public interface IReceiptService
{
    /// <summary>Answers once. A repetition does nothing.</summary>
    /// <exception cref="Core.Errors.ResourceNotFoundException">There is no such message.</exception>
    /// <exception cref="RequestRefusedException">The mail server does not take it. The message asks again.</exception>
    Task AnswerAsync(PrincipalScope scope, Guid messageId, ReceiptAnswer answer, CancellationToken cancellationToken);
}
