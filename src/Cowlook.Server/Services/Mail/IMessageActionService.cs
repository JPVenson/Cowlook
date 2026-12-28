using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

public interface IMessageActionService
{
    /// <summary>Changes messages at the server and then in the store. It returns when the server has confirmed.</summary>
    Task<MessageBatchResponse> ApplyAsync(PrincipalScope scope, MessageBatchRequest request, CancellationToken cancellationToken);
}
