using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Compose;

public interface IPeopleService
{
    /// <summary>People whose name or address begins with what somebody types: contacts, then people written to, then senders.</summary>
    Task<IReadOnlyList<MailAddress>> FindAsync(PrincipalScope scope, string text, CancellationToken cancellationToken);

    Task ForgetAsync(PrincipalScope scope, string address, CancellationToken cancellationToken);
}
