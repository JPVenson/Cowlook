using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class CategoryRepository(CowlookDbContext database) : ICategoryRepository
{
    public async Task<IReadOnlyList<CategoryDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await database.Categories.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value).OrderBy(row => row.SortOrder)
            .Select(row => new CategoryDto(row.Keyword, row.Name, row.Color)).ToArrayAsync(cancellationToken);

    public async Task ReplaceAsync(AccountScope scope, IReadOnlyList<CategoryDto> categories, CancellationToken cancellationToken)
    {
        if (!await database.Accounts.AnyAsync(row => row.Id == scope.AccountId.Value && row.PrincipalId == scope.PrincipalId.Value, cancellationToken))
        {
            throw new ResourceNotFoundException("account");
        }

        await database.Categories.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value).ExecuteDeleteAsync(cancellationToken);
        database.Categories.AddRange(categories.Select((category, index) => new CategoryEntity
        {
            AccountId = scope.AccountId.Value, Keyword = category.Keyword, Name = category.Name, Color = category.Color, SortOrder = index
        }));
        await database.SaveChangesAsync(cancellationToken);
    }
}
