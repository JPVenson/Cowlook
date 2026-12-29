using System.Globalization;
using System.IO.Compression;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Mail;

internal sealed class FolderExportService(IMessageRepository messages, IFolderRepository folders, IMailboxEngine engine, ComposeFiles files) : IFolderExportService
{
    /// <summary>So many are read from the store at once, so that a large folder does not lie in memory.</summary>
    private const int ChunkSize = 200;

    /// <summary>What an archive can say about the time of a file.</summary>
    private static readonly DateTimeOffset _earliest = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public async Task<FolderExport> PrepareAsync(PrincipalScope scope, Guid folderId, CancellationToken cancellationToken)
    {
        if (await folders.FindAsync(scope, new(folderId), cancellationToken) is not { IsSelectable: true } folder)
        {
            throw new ResourceNotFoundException("folder");
        }

        if (folder.Cursor is not { IsComplete: true })
        {
            // Half of a folder would look like all of it.
            throw new BackEndUnavailableException("The folder has not been read completely yet.");
        }

        var places = await messages.ListPlacesAsync(scope, [folder.Id], new(), MessageSortKey.ReceivedAt, cancellationToken);
        return new(new(scope.PrincipalId, folder.AccountId), folder, [.. places.OrderBy(place => place.ReceivedAt).ThenBy(place => place.Id.Value).Select(place => place.Id)],
            FileNames.Clean($"{(folder.Role == Cowlook.Core.Mail.FolderRoles.Inbox ? "Inbox" : folder.Name)}.zip"));
    }

    public async Task WriteAsync(FolderExport prepared, Stream target, CancellationToken cancellationToken)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var archive = await ZipArchive.CreateAsync(target, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancellationToken);
        foreach (var chunk in prepared.Messages.Chunk(ChunkSize))
        {
            var known = (await messages.ListAsync(new(prepared.Account.PrincipalId), chunk, cancellationToken)).ToDictionary(message => message.Id);
            foreach (var message in chunk.Select(id => known.GetValueOrDefault(id)).OfType<MessageDto>().Where(message => message.FolderId == prepared.Folder.Id))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await using var content = files.CreateTemporary();
                if (!await ReadAsync(prepared, message.Uid, content, cancellationToken))
                {
                    continue;
                }

                var name = string.Create(CultureInfo.InvariantCulture, $"{message.ReceivedAt:yyyy-MM-dd HHmm} {message.Subject}");
                var entry = archive.CreateEntry(FileNames.MakeUnique(FileNames.Clean($"{name.Trim()}.eml"), names), CompressionLevel.Fastest);
                entry.LastWriteTime = message.ReceivedAt < _earliest ? _earliest : message.ReceivedAt;
                content.Position = 0;
                await using var file = await entry.OpenAsync(cancellationToken);
                await content.CopyToAsync(file, cancellationToken);
            }
        }
    }

    /// <returns>False if it has been deleted or moved since the list was made.</returns>
    private async Task<bool> ReadAsync(FolderExport export, long uid, Stream target, CancellationToken cancellationToken)
    {
        try
        {
            return await engine.RunAsync(export.Account, JobPriority.Fill, async (store, _) =>
            {
                await store.ReadContentAsync(export.Folder.Path, export.Folder.Cursor!.UidValidity, uid, target, CancellationToken.None);
                return true;
            }, cancellationToken);
        }
        catch (ResourceNotFoundException)
        {
            return false;
        }
    }
}
