using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Sync;
using MimeKit;

namespace Cowlook.Server.Services.Mail;

internal sealed class MessageImportService(IFolderRepository folders, IMailboxEngine engine, ComposeFiles files, TimeProvider clock) : IMessageImportService
{
    private const long MaxFile = 50L * 1024 * 1024;
    private const long MaxMessage = 50L * 1024 * 1024;

    /// <summary>The mail server takes a strange message once in a while not. If it takes none any more, the reason is another one.</summary>
    private const int MostRefused = 5;
    private static readonly TimeSpan LongestRun = TimeSpan.FromSeconds(15);

    public async Task<ImportResponse> ImportAsync(PrincipalScope scope, Guid folderId, Stream file, int start, CancellationToken cancellationToken)
    {
        if (await folders.FindAsync(scope, new(folderId), cancellationToken) is not { IsSelectable: true } folder || folder.Role == FolderRoles.Drafts)
        {
            throw new ResourceNotFoundException("folder");
        }

        await using var copy = files.CreateTemporary();
        await StoreAsync(file, copy, cancellationToken);
        await using var archive = await MessageArchive.OpenAsync(copy, cancellationToken);
        if (archive.Count == 0)
        {
            throw new RequestRefusedException(ProblemCodes.NoMessages, "There is no message in this file.");
        }

        var account = new AccountScope(scope.PrincipalId, folder.AccountId);
        var (started, created, existing, failed, refused) = (clock.GetTimestamp(), 0, 0, 0, 0);
        var index = Math.Clamp(start, 0, archive.Count);
        while (index < archive.Count && (created + existing + failed == 0 || clock.GetElapsedTime(started) < LongestRun))
        {
            await using var content = files.CreateTemporary();
            var isReadable = await archive.CopyAsync(index++, content, MaxMessage, cancellationToken);
            if (!isReadable || await ReadHeaderAsync(content, cancellationToken) is not { } header)
            {
                failed++;
                continue;
            }

            try
            {
                var isNew = await engine.RunAsync(account, JobPriority.Command, (store, _) => AppendAsync(store, folder.Path, content, header), CancellationToken.None);
                (created, existing, refused) = (created + (isNew ? 1 : 0), existing + (isNew ? 0 : 1), 0);
            }
            catch (BackEndRefusedException) when (++refused < MostRefused)
            {
                failed++;
            }
        }

        engine.RequestSync(account);
        return new(archive.Count, created, existing, failed, index < archive.Count ? index : null);
    }

    /// <returns>False if the same message is there already.</returns>
    private static async Task<bool> AppendAsync(IMailStore store, string path, Stream content, (string? MessageId, DateTimeOffset Date) header)
    {
        if (header.MessageId is { } id && await store.FindAsync(path, id, CancellationToken.None) is not null)
        {
            return false;
        }

        content.Position = 0;
        await store.AppendAsync(path, content, isDraft: false, header.Date, CancellationToken.None);
        return true;
    }

    /// <summary>When a message had arrived is in no file for certain, so the day it was written counts.</summary>
    private async Task<(string? MessageId, DateTimeOffset Date)?> ReadHeaderAsync(Stream content, CancellationToken cancellationToken)
    {
        try
        {
            content.Position = 0;
            var headers = await HeaderList.LoadAsync(content, cancellationToken);
            var now = clock.GetUtcNow();
            var date = headers[HeaderId.Date] is { } text && MimeKit.Utils.DateUtils.TryParse(text, out var written) && written < now && written.Year > 1970 ? written : now;
            return headers.Count == 0 ? null : (headers[HeaderId.MessageId]?.Trim() is { Length: > 0 } id ? id : null, date);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static async Task StoreAsync(Stream file, Stream target, CancellationToken cancellationToken)
    {
        var buffer = new byte[81_920];
        while (await file.ReadAsync(buffer, cancellationToken) is > 0 and var length)
        {
            if (target.Length + length > MaxFile)
            {
                throw new RequestRefusedException(ProblemCodes.LimitExceeded, "The file is too large.");
            }

            await target.WriteAsync(buffer.AsMemory(0, length), cancellationToken);
        }
    }
}
