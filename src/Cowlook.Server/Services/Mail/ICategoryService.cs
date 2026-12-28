using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

public interface ICategoryService
{
    Task<IReadOnlyList<Category>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task<IReadOnlyList<Category>> ReplaceAsync(PrincipalScope scope, IReadOnlyList<Category> categories, CancellationToken cancellationToken);
}
