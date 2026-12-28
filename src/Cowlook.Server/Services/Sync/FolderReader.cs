using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Sync;

/// <summary>
/// Brings the store up to date, folder by folder (architecture/04, section 8). It is used by one job at a time and remembers
/// between them only what saves questions.
/// </summary>
internal sealed class FolderReader(AccountScope scope)
{
    private const int FirstPage = 50;
    private const int StepSize = 500;
    private static readonly TimeSpan NewMailAge = TimeSpan.FromMinutes(10);

    private readonly HashSet<string> _incomplete = new(StringComparer.Ordinal);
    private IReadOnlyList<RemoteFolder> _listed = [];
    private IReadOnlyList<FolderDto> _folders = [];
    private string? _address;

    /// <summary>Whether older messages wait to be fetched.</summary>
    public bool HasGaps => _incomplete.Count != 0;

    /// <summary>Something was not as it was known, so everything is looked at again.</summary>
    public void Forget() => _listed = [];

    /// <returns>Paths of the folders that have changed since they were read last, the most important first.</returns>
    public async Task<IReadOnlyList<string>> ListAsync(IMailStore store, IServiceProvider services, CancellationToken cancellationToken)
    {
        var listed = await store.ListFoldersAsync(cancellationToken);
        var principal = new PrincipalScope(scope.PrincipalId);
        _address ??= (await services.GetRequiredService<IAccountRepository>().ListAsync(principal, cancellationToken)).Single(account => account.Id == scope.AccountId).Address;
        var resolved = FolderRoleResolver.Resolve(listed);
        if (_listed.Count == 0)
        {
            await RefreshAsync(services, cancellationToken);
        }

        if (!listed.SequenceEqual(_listed) && !IsKnown(resolved))
        {
            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken);
            var change = await services.GetRequiredService<IChangeScopeRepository>().AdvanceAsync(scope, StateTypes.Folder, cancellationToken);
            await services.GetRequiredService<IFolderRepository>().ReplaceAllAsync(
                scope, resolved, change, services.GetRequiredService<TimeProvider>().GetUtcNow(), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            await PublishAsync(services, [StateTypes.Folder], null, null, cancellationToken);
        }

        _listed = listed;
        await RefreshAsync(services, cancellationToken);
        var tokens = listed.ToDictionary(folder => folder.Path, folder => folder.ChangeToken, StringComparer.Ordinal);
        return [.. _folders.Where(folder => folder.IsSelectable && !folder.IsShared && tokens.TryGetValue(folder.Path, out var token) && token != folder.SyncedToken)
            .Select(folder => folder.Path)];
    }

    /// <summary>Reads what is new in a folder, step by step.</summary>
    public async Task ReadAsync(IMailStore store, IServiceProvider services, string path, CancellationToken cancellationToken)
    {
        if (_folders.FirstOrDefault(folder => folder.Path == path) is not { } folder)
        {
            return;
        }

        var token = _listed.FirstOrDefault(listed => listed.Path == path)?.ChangeToken;
        var isFirst = folder.Cursor is null;
        FolderStep step;
        do
        {
            step = await store.ReadChangesAsync(path, folder.Cursor, folder.Cursor is null ? FirstPage : StepSize, cancellationToken);
            folder = await ApplyAsync(services, folder, step, step.HasMore ? null : token, isFirst, cancellationToken);
        }
        while (step.HasMore);
        await CompareAsync(store, services, folder, step, cancellationToken);
    }

    /// <summary>Reads the next older messages of a folder.</summary>
    /// <param name="folderId">Null for the most important folder that is not complete.</param>
    public async Task ReadOlderAsync(IMailStore store, IServiceProvider services, FolderId? folderId, CancellationToken cancellationToken)
    {
        var folder = _folders.FirstOrDefault(folder => folderId is null ? _incomplete.Contains(folder.Path) : folder.Id == folderId);
        if (folder is not { Cursor: { IsComplete: false } cursor })
        {
            if (folderId is null)
            {
                _incomplete.Clear();
            }

            return;
        }

        var step = await store.ReadOlderAsync(folder.Path, cursor, StepSize, cancellationToken);
        await ApplyAsync(services, folder, step, syncedToken: null, isFirst: true, cancellationToken, StateTypes.Older);
    }

    /// <summary>
    /// The number of messages has to agree at the end. If it does not, something was missed, and every known message is compared.
    /// </summary>
    private async Task CompareAsync(IMailStore store, IServiceProvider services, FolderDto folder, FolderStep last, CancellationToken cancellationToken)
    {
        if (folder.Cursor is not { IsComplete: true } cursor)
        {
            return;
        }

        var messages = services.GetRequiredService<IMessageRepository>();
        var known = await messages.ListMarksAsync(scope, folder.Id, cancellationToken);
        if (known.Count == last.Total)
        {
            return;
        }

        var actual = (await store.ReadMarksAsync(folder.Path, cursor, cancellationToken)).ToDictionary(item => item.Uid);
        var missing = actual.Keys.Except(known.Select(item => item.Uid)).ToArray();
        var fetched = new List<RemoteMessage>();
        foreach (var uids in missing.Chunk(StepSize))
        {
            fetched.AddRange(await store.ReadMessagesAsync(new(folder.Path, cursor.UidValidity, uids), withPreview: false, cancellationToken));
        }

        var step = new FolderStep(cursor, IsReset: false, fetched, [.. actual.Values],
            [.. known.Select(item => item.Uid).Where(uid => !actual.ContainsKey(uid))], actual.Count);
        await ApplyAsync(services, folder, step, syncedToken: null, isFirst: true, cancellationToken);
    }

    private async Task<FolderDto> ApplyAsync(IServiceProvider services, FolderDto folder, FolderStep step, string? syncedToken, bool isFirst,
        CancellationToken cancellationToken, string stateType = StateTypes.Message)
    {
        AppliedStepDto applied;
        var hasContent = step.IsReset || step.Messages.Count != 0 || step.Marks.Count != 0 || step.Removed.Count != 0;
        await using (var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken))
        {
            var changes = services.GetRequiredService<IChangeScopeRepository>();
            var change = hasContent ? await changes.AdvanceAsync(scope, stateType, cancellationToken) : folder.ContentChange;
            applied = await services.GetRequiredService<IMessageRepository>().ApplyAsync(scope, folder.Id, step, _address!, syncedToken, change, cancellationToken);
            if (hasContent)
            {
                change = await changes.AdvanceAsync(scope, StateTypes.Folder, cancellationToken);
                await services.GetRequiredService<IFolderRepository>().UpdateCountsAsync(scope, folder.Id, step.Total,
                    step.Cursor.IsComplete ? null : _listed.FirstOrDefault(listed => listed.Path == folder.Path)?.Unread ?? folder.Unread, change, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        if (hasContent)
        {
            var newMail = isFirst || folder.Role != FolderRoles.Inbox ? [] : await FindNewMailAsync(services, applied.Added, cancellationToken);
            await PublishAsync(services, stateType == StateTypes.Message ? [StateTypes.Message, StateTypes.Folder] : [StateTypes.Folder], folder.Id, newMail, cancellationToken);
        }

        await RefreshAsync(services, cancellationToken);
        return _folders.FirstOrDefault(known => known.Id == folder.Id) ?? folder;
    }

    /// <summary>Whether the store has the folders exactly like this. Then no counter moves, and nobody reads anything again.</summary>
    private bool IsKnown(IReadOnlyList<ListedFolderDto> resolved)
    {
        var known = _folders.ToDictionary(folder => folder.Path, StringComparer.Ordinal);
        var paths = _folders.ToDictionary(folder => folder.Id, folder => folder.Path);
        return resolved.Count == known.Count && resolved.All(folder => known.TryGetValue(folder.Path, out var stored)
            && (folder.Name, folder.Role, folder.IsSelectable, folder.IsShared) == (stored.Name, stored.Role, stored.IsSelectable, stored.IsShared)
            && folder.ParentPath == (stored.ParentId is { } parent ? paths.GetValueOrDefault(parent) : null)
            && (stored.Cursor is { IsComplete: true } || (folder.Total, folder.Unread) == (stored.Total, stored.Unread)));
    }

    private async Task RefreshAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        _folders = await services.GetRequiredService<IFolderRepository>().ListAsync(new(scope.PrincipalId), [scope.AccountId], cancellationToken);
        _incomplete.Clear();
        _incomplete.UnionWith(_folders.Where(folder => folder.Cursor is { IsComplete: false }).Select(folder => folder.Path));
    }

    private async Task<IReadOnlyList<MessageId>> FindNewMailAsync(IServiceProvider services, IReadOnlyList<MessageId> added, CancellationToken cancellationToken)
    {
        if (added.Count == 0)
        {
            return [];
        }

        var limit = services.GetRequiredService<TimeProvider>().GetUtcNow() - NewMailAge;
        return [.. (await services.GetRequiredService<IMessageRepository>().ListAsync(new(scope.PrincipalId), added, cancellationToken))
            .Where(message => !message.IsSeen && message.ReceivedAt >= limit).Take(20).Select(message => message.Id)];
    }

    private Task PublishAsync(IServiceProvider services, string[] types, FolderId? folder, IReadOnlyList<MessageId>? newMail, CancellationToken cancellationToken) =>
        services.GetRequiredService<ChangePublisher>().PublishAsync(scope, types, folder is null ? null : [folder.Value], newMail, cancellationToken);
}
