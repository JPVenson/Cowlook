using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Groupware;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Mail;

internal sealed class FolderSharingService(
    IFolderRepository folders, IAccountRepository accounts, MailServers servers, IMailboxEngine engine, IGroupwareEngine groupware, IAuditRepository audit, IUnitOfWork unitOfWork, TimeProvider clock)
    : IFolderSharingService
{
    private static readonly string[] Everybody = ["anyone", "authenticated"];

    public async Task<FolderShareList> ListAsync(PrincipalScope scope, Guid folderId, CancellationToken cancellationToken)
    {
        var (folder, account) = await FindAsync(scope, folderId, cancellationToken);
        return await RunAsync(account, store => ReadAsync(store, folder, account), cancellationToken);
    }

    public async Task<FolderShareList> ShareAsync(PrincipalScope scope, Guid folderId, FolderShareRequest request, CancellationToken cancellationToken)
    {
        var (folder, account) = await FindAsync(scope, folderId, cancellationToken);
        var rights = request.Rights.Select(ToRight).Aggregate((all, right) => all | right);
        var paths = await FindPathsAsync(scope, folder, request.Scope, cancellationToken);
        var person = request.Person.Trim();
        var known = await RunAsync(account, store => store.ListGrantsAsync(folder.Path, CancellationToken.None), cancellationToken);
        if (known.All(grant => grant.Person != person))
        {
            person = person.ToLowerInvariant();
            await RequirePersonAsync(account, person, cancellationToken);
        }

        RefuseSelf(account, person);
        var list = await RunAsync(account, async store =>
        {
            await store.SetGrantAsync(paths, person, rights, CancellationToken.None);
            return await ReadAsync(store, folder, account);
        }, cancellationToken);
        await NoteAsync(account, AuditEvents.FolderShared, $"{person}: {string.Join(", ", request.Rights)}; {Describe(folder, paths, request.Scope)}");
        return list;
    }

    public async Task<FolderShareList> UnshareAsync(PrincipalScope scope, Guid folderId, string person, string reach, CancellationToken cancellationToken)
    {
        var (folder, account) = await FindAsync(scope, folderId, cancellationToken);
        RefuseSelf(account, person);
        var paths = await FindPathsAsync(scope, folder, reach, cancellationToken);
        var list = await RunAsync(account, async store =>
        {
            await store.SetGrantAsync(paths, person, FolderRights.None, CancellationToken.None);
            return await ReadAsync(store, folder, account);
        }, cancellationToken);
        await NoteAsync(account, AuditEvents.FolderUnshared, $"{person}; {Describe(folder, paths, reach)}");
        return list;
    }

    private static string Describe(FolderDto folder, IReadOnlyList<string> paths, string reach) => reach == "folder" ? folder.Path : $"{folder.Path} and more, {paths.Count} folders";

    /// <summary>The names of the contract stand in the order of the flags.</summary>
    private static FolderRights ToRight(string name) => FolderRightNames.All.ToList().IndexOf(name) is >= 0 and var index
        ? (FolderRights)(1 << index) : throw GroupwareRefusedException.Invalid("/rights", "There is no such right.");

    private static void RefuseSelf(AccountDto account, string person)
    {
        if (string.Equals(person, account.Address, StringComparison.OrdinalIgnoreCase))
        {
            throw GroupwareRefusedException.Invalid("/person", "This is the person themselves.");
        }
    }

    private static async Task<FolderShareList> ReadAsync(IMailStore store, FolderDto folder, AccountDto account) =>
        new([.. (await store.ListGrantsAsync(folder.Path, CancellationToken.None))

            // Entries that begin with a minus take rights away. No program of today makes them.
            .Where(grant => !string.Equals(grant.Person, account.Address, StringComparison.OrdinalIgnoreCase) && grant.Person != "owner" && !grant.Person.StartsWith('-'))
            .Select(grant => new FolderShare(grant.Person,
                Everybody.Contains(grant.Person, StringComparer.Ordinal) ? "everybody" : grant.Person.StartsWith("group", StringComparison.Ordinal) && grant.Person.Contains('=', StringComparison.Ordinal) ? "group" : "person",
                [.. FolderRightNames.All.Where(name => grant.Rights.HasFlag(ToRight(name)))]))
            .OrderBy(share => share.Kind == "person").ThenBy(share => share.Person, StringComparer.OrdinalIgnoreCase)]);

    /// <summary>
    /// The mail server takes any name. The calendar server of mailcow knows who has a mailbox; where nobody can be asked, the address
    /// is believed, because an entry for nobody opens nothing.
    /// </summary>
    private async Task RequirePersonAsync(AccountDto account, string person, CancellationToken cancellationToken)
    {
        if (!AddressPattern.IsAddress(person))
        {
            throw GroupwareRefusedException.Invalid("/person", "This is no mail address.");
        }

        bool isKnown;
        try
        {
            isKnown = await groupware.RunAsync(account.Scope, async (providers, _) =>
                providers.Calendars.Sharing is not { } sharing || await sharing.FindPersonAsync(person, CancellationToken.None) is not null, cancellationToken);
        }
        catch (ProviderException)
        {
            isKnown = true;
        }

        if (!isKnown)
        {
            throw GroupwareRefusedException.Invalid("/person", "There is no mailbox with this address at this mail server.");
        }
    }

    private async Task<IReadOnlyList<string>> FindPathsAsync(PrincipalScope scope, FolderDto folder, string reach, CancellationToken cancellationToken) =>
        reach == "folder" ? [folder.Path]
            : [.. (await folders.ListAsync(scope, [folder.AccountId], cancellationToken)).Where(other => other is { IsShared: false, IsSelectable: true }
                && (reach == "mailbox" || other.Id == folder.Id || other.Path.StartsWith($"{folder.Path}/", StringComparison.Ordinal))).Select(other => other.Path)];

    private async Task<T> RunAsync<T>(AccountDto account, Func<IMailStore, Task<T>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await engine.RunAsync(account.Scope, JobPriority.Command, (store, _) => work(store), cancellationToken);
        }
        catch (NotSupportedException)
        {
            throw new RequestRefusedException(ProblemCodes.UnsupportedByAccount, "The mail server lets nobody share folders.");
        }
    }

    private async Task NoteAsync(AccountDto account, string name, string detail)
    {
        await using var transaction = await unitOfWork.BeginAsync(CancellationToken.None);
        audit.Add(new(clock.GetUtcNow(), name, null, account.PrincipalId, account.Id, Detail: detail));
        await transaction.CommitAsync(CancellationToken.None);
    }

    private async Task<(FolderDto Folder, AccountDto Account)> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var folder = await folders.FindAsync(scope, new(id), cancellationToken) ?? throw new ResourceNotFoundException("folder");
        var account = (await accounts.ListAsync(scope, cancellationToken)).First(account => account.Id == folder.AccountId);

        // Who somebody can share with is only known of the own server.
        return folder is { IsShared: false, IsSelectable: true } && account.BackEndId == servers.Own.Id ? (folder, account)
            : throw new RequestRefusedException(ProblemCodes.UnsupportedByAccount, "This folder cannot be shared from here.");
    }
}
