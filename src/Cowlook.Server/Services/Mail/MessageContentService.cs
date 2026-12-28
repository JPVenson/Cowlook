using System.IO.Compression;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Rendering;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Mail;

internal sealed class MessageContentService(
    IMessageRepository messages, ITrustedSenderRepository trusted, IMessageListService lists, IMailboxEngine engine, MessageCache cache, RenderPool renderer,
    IMessageReader reader, RemoteImageAddress remoteImages, IFolderRepository folders,
    HostingOptions hosting, ContentOptions content, ComposeFiles files,
    BackEndOptions backEnd, RemoteImageClient outbound, ReceiptFinder receipts) : IMessageContentService
{
    private const long MaxArchive = 1L << 30;
    private const int MaxText = 1024 * 1024;

    public async Task<MessageBody> GetBodyAsync(PrincipalScope scope, Guid id, bool showRemote, bool asText, CancellationToken cancellationToken)
    {
        var detail = await lists.FindAsync(scope, id, cancellationToken) ?? throw new ResourceNotFoundException("message");
        await using var raw = await OpenAsync(scope, id, cancellationToken);
        var isTrusted = detail.Summary.From is { } from && await trusted.ContainsAsync(scope, from.Address.ToLowerInvariant(), cancellationToken);
        var isJunk = isTrusted && (await folders.FindAsync(scope, new(detail.Summary.FolderId), cancellationToken))?.Role == FolderRoles.Junk;
        var isShown = content.RemoteContentEnabled && (showRemote || (isTrusted && !isJunk));
        var images = $"{hosting.PublicUrl}{Routes.ApiPrefix}/images/";
        var rendered = await renderer.RenderAsync(scope.PrincipalId, () => OpenAsync(scope, id, CancellationToken.None), new RenderOptions
        {
            ImageSource = images,
            InlineImageUrl = image => $"{images}parts/{id}/{Uri.EscapeDataString(image.PartId)}",
            RemoteImageUrl = isShown ? reference => $"{images}remote/{remoteImages.Protect(scope, reference.Target)}" : null,
            TextOnly = asText || content.TextOnly
        }, cancellationToken);
        var body = rendered.Body;
        var headers = await RawHeaders.ReadAsync(raw, cancellationToken);
        return new(detail,
            new(ToName(body.State), body.HasOwnColours, body.IsTruncated || rendered.Content.IsTruncated, body.RemoteContent.References.Count,
                isShown && body.RemoteContent.References.Count != 0, body.RemoteContent.TrackersRemoved,
                [.. body.LinkWarnings.Select(warning => new LinkNotice(ToName(warning.Reason), warning.Host))],
                rendered.Content.IsSigned, rendered.Content.IsEncrypted, isTrusted,
                ListHeaders.IsForged(headers, backEnd.Hostname), ListHeaders.ReadUnsubscribe(headers), await receipts.FindAsync(scope, detail, headers, cancellationToken)),
            body.Html, body.Text,
            [.. rendered.Content.Attachments.Select(attachment => new AttachmentSummary(attachment.PartId, attachment.Name, attachment.MediaType, attachment.Size,
                attachment.IsInline, attachment.MediaType is "image/png" or "image/jpeg" or "image/gif" or "image/webp", PlainText.IsText(attachment.MediaType, attachment.Name)))]);
    }

    public async Task<MessageHeaders> GetHeadersAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        await using var raw = await OpenAsync(scope, id, cancellationToken);
        return new(await RawHeaders.ReadTextAsync(raw, cancellationToken), ListHeaders.ReadAuthentication(await RawHeaders.ReadAsync(raw, cancellationToken), backEnd.Hostname));
    }

    public async Task<AttachmentText> GetTextAsync(PrincipalScope scope, Guid id, string partId, CancellationToken cancellationToken)
    {
        await using var file = (await OpenPartAsync(scope, id, partId, cancellationToken)).Content;
        var buffer = new byte[MaxText + 1];
        var length = await file.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        var bytes = buffer.AsSpan(0, Math.Min(length, MaxText));
        return PlainText.IsBinary(bytes) ? throw new RequestRefusedException(ProblemCodes.UnsupportedMediaType, "This is no text.") : new(PlainText.Decode(bytes), length > MaxText);
    }

    public async Task UnsubscribeAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        await using var raw = await OpenAsync(scope, id, cancellationToken);
        var target = ListHeaders.FindOneClick(await RawHeaders.ReadAsync(raw, cancellationToken)) ?? throw new RequestRefusedException(ProblemCodes.UnsupportedByAccount);
        if (!await outbound.UnsubscribeAsync(target, cancellationToken))
        {
            throw new BackEndRefusedException("The sender's server did not accept the request.");
        }
    }

    public async Task<MessageFile> OpenRawAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var detail = await lists.FindAsync(scope, id, cancellationToken) ?? throw new ResourceNotFoundException("message");
        return new(await OpenAsync(scope, id, cancellationToken), FileNames.Clean($"{detail.Summary.Subject ?? "message"}.eml"));
    }

    public async Task<MessageFile> OpenPartAsync(PrincipalScope scope, Guid id, string partId, CancellationToken cancellationToken)
    {
        var raw = await OpenAsync(scope, id, cancellationToken);
        try
        {
            var attachment = reader.Read(raw).Attachments.FirstOrDefault(attachment => attachment.PartId == partId);
            return attachment is null || reader.OpenPart(raw, partId) is not { } part ? throw new ResourceNotFoundException("attachment")
                : new(new OwningStream(part, raw), FileNames.Clean(attachment.Name));
        }
        catch
        {
            await raw.DisposeAsync();
            throw;
        }
    }

    public async Task<MessageFile> OpenArchiveAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var detail = await lists.FindAsync(scope, id, cancellationToken) ?? throw new ResourceNotFoundException("message");
        await using var raw = await OpenAsync(scope, id, cancellationToken);

        // On the disk of the data and not in the directory for temporary files, which is in memory and small in a container.
        var target = files.CreateTemporary();
        try
        {
            await using (var archive = await ZipArchive.CreateAsync(target, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancellationToken))
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var attachment in reader.Read(raw).Attachments.Where(attachment => !attachment.IsInline))
                {
                    if (reader.OpenPart(raw, attachment.PartId) is not { } part || target.Length > MaxArchive)
                    {
                        continue;
                    }

                    await using (part)
                    {
                        var entry = archive.CreateEntry(FileNames.MakeUnique(FileNames.Clean(attachment.Name), names), CompressionLevel.Fastest);
                        await using var content = await entry.OpenAsync(cancellationToken);
                        await part.CopyToAsync(content, cancellationToken);
                    }
                }
            }

            target.Position = 0;
            return new(target, FileNames.Clean($"{detail.Summary.Subject ?? "attachments"}.zip"));
        }
        catch
        {
            await target.DisposeAsync();
            throw;
        }
    }

    private async Task<FileStream> OpenAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        if (await messages.ListTargetsAsync(scope, [new(id)], cancellationToken) is not [var target])
        {
            throw new ResourceNotFoundException("message");
        }

        return await cache.OpenAsync(target.Account.AccountId, target.Id, file => engine.RunAsync(target.Account, JobPriority.Interactive, async (store, _) =>
        {
            await store.ReadContentAsync(target.Path, target.UidValidity, target.Uid, file, CancellationToken.None);
            return true;
        }, CancellationToken.None));
    }

    private static string ToName<T>(T value)
        where T : struct, Enum
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
