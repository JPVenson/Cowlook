using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Sync;

/// <summary>Announces what a committed transaction has changed. It never runs before the commit.</summary>
internal sealed class ChangePublisher(IStateService states, ChangeHub hub)
{
    /// <param name="folders">Null if any folder may be affected.</param>
    public async Task PublishAsync(AccountScope scope, IReadOnlyList<string> types, IReadOnlyList<FolderId>? folders,
        IReadOnlyList<MessageId>? newMail, CancellationToken cancellationToken)
    {
        var tokens = (await states.GetAsync(new PrincipalScope(scope.PrincipalId), cancellationToken)).Accounts[scope.AccountId.Value];
        foreach (var type in types)
        {
            hub.Publish(scope.PrincipalId, new(new ChangeEvent(scope.AccountId.Value, type, tokens[type],
                type == StateTypes.Message ? folders?.Select(folder => folder.Value).ToArray() : null,
                type == StateTypes.Message && newMail is { Count: > 0 } ? [.. newMail.Select(id => id.Value)] : null)));
        }
    }

    /// <param name="changes">Types with the calendars or address books concerned, or null if any may be affected.</param>
    public async Task PublishAsync(
        AccountScope scope, IReadOnlyDictionary<string, IReadOnlyList<Guid>?> changes, CancellationToken cancellationToken)
    {
        var tokens = (await states.GetAsync(new PrincipalScope(scope.PrincipalId), cancellationToken)).Accounts[scope.AccountId.Value];
        foreach (var (type, containers) in changes)
        {
            hub.Publish(scope.PrincipalId, new(new ChangeEvent(scope.AccountId.Value, type, tokens[type], containers)));
        }
    }

    public async Task PublishAsync(PrincipalScope scope, string type, CancellationToken cancellationToken) =>
        hub.Publish(scope.PrincipalId, new(new ChangeEvent(null, type, (await states.GetAsync(scope, cancellationToken)).Principal[type])));
}
