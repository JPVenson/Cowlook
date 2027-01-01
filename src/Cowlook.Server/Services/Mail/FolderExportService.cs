using System.Globalization;
using System.IO.Compression;
using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Exports;
using Cowlook.Server.Services.Sync;
using Microsoft.Extensions.Localization;

namespace Cowlook.Server.Services.Mail;

internal sealed class FolderExportService(
    IMessageRepository messages, IFolderRepository folders, IMailboxEngine engine, ComposeFiles files, ExportTurns turns, IStringLocalizer<ExportTexts> texts, TimeProvider clock) : IFolderExportService
{
    /// <summary>So many are read from the store at once, so that a large folder does not lie in memory.</summary>
    private const int ChunkSize = 200;

    /// <summary>Longer paths make trouble where somebody unpacks the archive.</summary>
    private const int LongestName = 100;

    /// <summary>After so many messages in a row without a connection the mail server is gone, and not a message damaged.</summary>
    private const int MostWithoutConnection = 3;

    /// <summary>What an archive can say about the time of a file.</summary>
    private static readonly DateTimeOffset _earliest = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero), _latest = new(2107, 12, 30, 0, 0, 0, TimeSpan.Zero);

    /// <summary>A mail server that starts again should not end the work of an hour.</summary>
    private static readonly TimeSpan[] _pauses = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5)];

    public async Task<FolderExportCheck> CheckAsync(PrincipalScope scope, Guid folderId, CancellationToken cancellationToken)
    {
        var folder = await FindAsync(scope, folderId, cancellationToken);
        return new(turns.IsTaken(scope.PrincipalId) ? "running" : folder.Cursor is { IsComplete: true } ? "ready" : "incomplete");
    }

    public async Task<FolderExport> PrepareAsync(PrincipalScope scope, Guid folderId, CancellationToken cancellationToken)
    {
        var folder = await FindAsync(scope, folderId, cancellationToken);
        if (folder.Cursor is not { IsComplete: true })
        {
            // Half of a folder would look like all of it.
            throw new BackEndUnavailableException("The folder has not been read completely yet.");
        }

        var turn = turns.TryTake(scope.PrincipalId) ?? throw new RequestRefusedException(ProblemCodes.RateLimited, "Another folder is being saved.");
        try
        {
            var places = await messages.ListPlacesAsync(scope, [folder.Id], new(), MessageSortKey.ReceivedAt, cancellationToken);
            return new(new(scope.PrincipalId, folder.AccountId), folder, [.. places.OrderBy(place => place.ReceivedAt).ThenBy(place => place.Id.Value).Select(place => place.Id)],
                FileNames.Clean($"{(folder.Role == Cowlook.Core.Mail.FolderRoles.Inbox ? "Inbox" : folder.Name)}.zip", LongestName), turn);
        }
        catch
        {
            turn.Dispose();
            throw;
        }
    }

    public async Task WriteAsync(FolderExport prepared, Stream target, CancellationToken cancellationToken)
    {
        using var turn = prepared.Turn;
        var (names, leftOut, withoutConnection) = (new HashSet<string>(StringComparer.OrdinalIgnoreCase), new List<string>(), 0);
        await using var archive = await ZipArchive.CreateAsync(target, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancellationToken);
        foreach (var chunk in prepared.Messages.Chunk(ChunkSize))
        {
            var known = (await messages.ListAsync(new(prepared.Account.PrincipalId), chunk, cancellationToken)).ToDictionary(message => message.Id);
            foreach (var message in chunk.Select(id => known.GetValueOrDefault(id)).OfType<MessageDto>().Where(message => message.FolderId == prepared.Folder.Id))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = FileNames.Clean($"{string.Create(CultureInfo.InvariantCulture, $"{message.ReceivedAt:yyyy-MM-dd HHmm} {message.Subject}").Trim()}.eml", LongestName);
                try
                {
                    await using var content = await ReadAsync(prepared, message.Uid, cancellationToken);
                    withoutConnection = 0;
                    if (content is not null)
                    {
                        var entry = archive.CreateEntry(FileNames.MakeUnique(name, names), CompressionLevel.Fastest);
                        entry.LastWriteTime = message.ReceivedAt < _earliest ? _earliest : message.ReceivedAt > _latest ? _latest : message.ReceivedAt;
                        await using var file = await entry.OpenAsync(cancellationToken);
                        await content.CopyToAsync(file, cancellationToken);
                    }
                }
                catch (BackEndRefusedException)
                {
                    leftOut.Add(name);
                }
                catch (BackEndUnavailableException) when (++withoutConnection < MostWithoutConnection)
                {
                    // Some mail servers hang up when they come to a damaged message.
                    leftOut.Add(name);
                }
            }
        }

        if (leftOut.Count != 0)
        {
            await LeftOutEntries.WriteAsync(archive, texts["LeftOut.file"], $"{texts["LeftOut.messages"].Value}\r\n\r\n{string.Join("\r\n", leftOut)}\r\n", cancellationToken);
        }
    }

    private async Task<FolderDto> FindAsync(PrincipalScope scope, Guid folderId, CancellationToken cancellationToken) =>
        await folders.FindAsync(scope, new(folderId), cancellationToken) is { IsSelectable: true } folder ? folder : throw new ResourceNotFoundException("folder");

    /// <returns>Null if it has been deleted or moved since the list was made.</returns>
    private async Task<Stream?> ReadAsync(FolderExport export, long uid, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var content = files.CreateTemporary();
            try
            {
                await engine.RunAsync(export.Account, JobPriority.Fill, async (store, _) =>
                {
                    await store.ReadContentAsync(export.Folder.Path, export.Folder.Cursor!.UidValidity, uid, content, CancellationToken.None);
                    return true;
                }, cancellationToken);
                content.Position = 0;
                return content;
            }
            catch (Exception exception)
            {
                await content.DisposeAsync();
                if (exception is ResourceNotFoundException)
                {
                    return null;
                }

                if (exception is not BackEndUnavailableException || attempt == _pauses.Length)
                {
                    throw;
                }
            }

            await Task.Delay(_pauses[attempt], clock, cancellationToken);
        }
    }
}
