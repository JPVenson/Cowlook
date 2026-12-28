using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface ICategoryRepository
{
    /// <summary>In the order of the person, or empty if they have never changed anything.</summary>
    Task<IReadOnlyList<CategoryDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task ReplaceAsync(AccountScope scope, IReadOnlyList<CategoryDto> categories, CancellationToken cancellationToken);
}
