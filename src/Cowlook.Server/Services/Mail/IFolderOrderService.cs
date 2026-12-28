using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

/// <summary>The order of folders by hand. No mail server knows one, so it is kept here and follows the person to every browser.</summary>
public interface IFolderOrderService
{
    Task ArrangeAsync(PrincipalScope scope, FolderArrangeRequest request, CancellationToken cancellationToken);
}
