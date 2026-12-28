using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Mail;

internal sealed class CategoryService(
    ICategoryRepository categories, IAccountRepository accounts, IChangeScopeRepository changes, IUnitOfWork unitOfWork, ChangePublisher publisher) : ICategoryService
{
    /// <summary>The five labels of SOGo and Thunderbird. Whoever comes from there finds the messages labelled as they left them.</summary>
    private static readonly Category[] Usual =
    [
        new("$label1", null, "#D13438"), new("$label2", null, "#CA5010"), new("$label3", null, "#498205"), new("$label4", null, "#0F6CBD"), new("$label5", null, "#8764B8")
    ];

    public async Task<IReadOnlyList<Category>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await categories.ListAsync(scope, cancellationToken) is { Count: > 0 } own ? [.. own.Select(category => new Category(category.Keyword, category.Name, category.Color))] : Usual;

    public async Task<IReadOnlyList<Category>> ReplaceAsync(PrincipalScope scope, IReadOnlyList<Category> wanted, CancellationToken cancellationToken)
    {
        var account = (await accounts.ListAsync(scope, cancellationToken)).First(account => account.IsPrimary).Scope;
        var distinct = wanted.DistinctBy(category => category.Keyword, StringComparer.OrdinalIgnoreCase)
            .Select(category => new CategoryDto(category.Keyword.ToLowerInvariant(), string.IsNullOrWhiteSpace(category.Name) ? null : category.Name.Trim(), category.Color.ToUpperInvariant())).ToArray();
        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            await changes.AdvanceAsync(account, StateTypes.Category, cancellationToken);
            await categories.ReplaceAsync(account, distinct, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        await publisher.PublishAsync(account, [StateTypes.Category], null, null, cancellationToken);
        return await ListAsync(scope, cancellationToken);
    }
}
