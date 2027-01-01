using System.IO.Compression;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Cryptography;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Rendering;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Keys;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Mail;

internal sealed class MessageContentService(
    IMessageRepository messages, ITrustedSenderRepository trusted, IMessageListService lists, IMailboxEngine engine, MessageCache cache, RenderPool renderer,
    IMessageReader reader, RemoteImageAddress remoteImages, LeaveAddress leaving, IFolderRepository folders,
    PublicAddress address, ContentOptions content, ComposeFiles files,
    IAccountRepository accounts, MailServers servers, RemoteImageClient outbound, ReceiptFinder receipts, MessageOpener opener, MessageKeys brought) : IMessageContentService
{
    private const long MaxArchive = 1L << 30;
    private const int MaxText = 1024 * 1024;

    /// <summary>Between the place of an attached message and a place in it: <c>2~1.2</c>.</summary>
    private const char Inside = '~';

    /// <summary>So many messages can lie in each other.</summary>
    private const int MaxLayers = 6;

    public async Task<MessageBody> GetBodyAsync(PrincipalScope scope, Guid id, bool showRemote, bool asText, CancellationToken cancellationToken)
    {
        var detail = await lists.FindAsync(scope, id, cancellationToken) ?? throw new ResourceNotFoundException("message");
        await using var raw = await OpenAsync(scope, id, cancellationToken);
        var isTrusted = detail.Summary.From is { } from && await trusted.ContainsAsync(scope, from.Address.ToLowerInvariant(), cancellationToken);
        var isJunk = isTrusted && (await folders.FindAsync(scope, new(detail.Summary.FolderId), cancellationToken))?.Role == FolderRoles.Junk;
        var (readable, opened) = await ReadOpenedAsync(scope, id, cancellationToken);
        Stream? next = readable;
        await using var owned = readable;

        // The address of a picture could carry the decrypted text away, so a message that came encrypted never loads any.
        var isShown = content.RemoteContentEnabled && opened.Encryption == EncryptionState.None && (showRemote || (isTrusted && !isJunk));
        var rendered = await RenderAsync(scope, id, within: "", async () =>
        {
            // The second attempt needs a stream of its own, because the first one may still read.
            var first = Interlocked.Exchange(ref next, null);
            return first ?? (await ReadOpenedAsync(scope, id, CancellationToken.None)).Readable;
        }, isShown, asText, cancellationToken);
        var headers = await RawHeaders.ReadAsync(raw, cancellationToken);
        var protection = await opener.DescribeAsync(scope, opened, detail.Summary.From?.Address, cancellationToken);
        if (protection is { Signatures.Count: > 0 } && (await FindKeysAsync(scope, id, cancellationToken)) is { Count: > 0 } offered)
        {
            protection = protection with { BringsKey = !await opener.KnowsAllAsync(scope, offered, cancellationToken) };
        }

        var (reply, forward) = await FindSentAsync(scope, detail, cancellationToken);
        return new(detail,
            Describe(rendered, isShown) with
            {
                Reply = reply, Forward = forward,
                IsTrustedSender = isTrusted, IsForged = ListHeaders.IsForged(headers, await FindServerNameAsync(scope, detail.Summary.AccountId, cancellationToken)), Unsubscribe = ListHeaders.ReadUnsubscribe(headers),
                Receipt = await receipts.FindAsync(scope, detail, headers, cancellationToken),
                Protection = protection
            },
            rendered.Body.Html, rendered.Body.Text, ListAttachments(rendered, within: ""));
    }

    /// <summary>What the person has written about the message. Most messages have no mark of it, and then nobody has to look.</summary>
    private async Task<(SentAnswer? Reply, SentAnswer? Forward)> FindSentAsync(PrincipalScope scope, MessageDetail detail, CancellationToken cancellationToken)
    {
        if (detail is not { Summary: { IsAnswered: true } or { IsForwarded: true }, InternetMessageId: { } id })
        {
            return default;
        }

        // The clocks of two mail servers can differ.
        var sent = await messages.ListSentAboutAsync(new(scope.PrincipalId, new(detail.Summary.AccountId)), id, detail.Summary.ReceivedAt.AddDays(-1).ToUniversalTime(), cancellationToken);
        return (Find(isForward: false), Find(isForward: true));

        SentAnswer? Find(bool isForward) =>
            sent.FirstOrDefault(message => ReplyPlan.IsForward(message.Subject) == isForward) is { } found ? new(found.Id.Value, found.SentAt ?? found.ReceivedAt) : null;
    }

    public async Task<AttachedMessage> GetAttachedAsync(PrincipalScope scope, Guid id, string partId, bool showRemote, CancellationToken cancellationToken)
    {
        var (attached, opened, isSecret) = await OpenAttachedAsync(cancellationToken);
        await using var message = attached;
        var letterhead = reader.ReadLetterhead(message);
        var isShown = content.RemoteContentEnabled && showRemote && !isSecret;
        var within = $"{partId}{Inside}";
        var rendered = await RenderAsync(scope, id, within, async () => (await OpenAttachedAsync(CancellationToken.None)).Message, isShown, asText: false, cancellationToken);
        return new(letterhead.From?.ToAddress(), letterhead.To.ToAddresses(), letterhead.Cc.ToAddresses(), opened.Subject ?? letterhead.Subject, letterhead.Date,
            Describe(rendered, isShown) with { Protection = await opener.DescribeAsync(scope, opened, letterhead.From?.Address, cancellationToken) },
            rendered.Body.Html, ListAttachments(rendered, within));

        async Task<(Stream Message, OpenedMessage Opened, bool IsSecret)> OpenAttachedAsync(CancellationToken token)
        {
            var (around, last, isSecret) = await OpenAroundAsync(scope, id, partId, token);
            await using (around)
            {
                var (inner, opened) = await ExtractAsync(scope, around, last, isSecret, token);
                return (inner, opened, isSecret || opened.Encryption != EncryptionState.None);
            }
        }
    }

    /// <param name="within">What the ids of the parts begin with, for a message that is attached to the one with this id.</param>
    private Task<RenderedMessage> RenderAsync(
        PrincipalScope scope, Guid id, string within, Func<Task<Stream>> open, bool isShown, bool asText, CancellationToken cancellationToken)
    {
        var images = $"{address.Value}{Routes.ApiPrefix}/images/";
        return renderer.RenderAsync(scope.PrincipalId, open, new RenderOptions
        {
            ImageSource = images,
            InlineImageUrl = image => $"{images}parts/{id}/{Uri.EscapeDataString(within + image.PartId)}",
            RemoteImageUrl = isShown ? reference => $"{images}remote/{remoteImages.Protect(scope, reference.Target)}" : null,
            MailLink = link => $"{address.Value}mail/compose/new?link={Uri.EscapeDataString(link)}",
            WarnedLink = (target, shown, reason) => $"{address.Value}{leaving.Create(new(target, shown, ToName(reason)))}",
            TextOnly = asText || content.TextOnly
        }, cancellationToken);
    }

    private static BodyInfo Describe(RenderedMessage rendered, bool isShown)
    {
        var body = rendered.Body;
        return new(ToName(body.State), body.HasOwnColours, body.IsTruncated || rendered.Content.IsTruncated, body.RemoteContent.References.Count,
            isShown && body.RemoteContent.References.Count != 0, body.RemoteContent.TrackersRemoved,
            [.. body.LinkWarnings.Select(warning => new LinkNotice(ToName(warning.Reason), warning.Host))],
            rendered.Content.IsSigned, rendered.Content.IsEncrypted, IsTrustedSender: false);
    }

    private static IReadOnlyList<AttachmentSummary> ListAttachments(RenderedMessage rendered, string within) =>
        [.. rendered.Content.Attachments.Select(attachment => new AttachmentSummary(within + attachment.PartId, attachment.Name, attachment.MediaType, attachment.Size,
            attachment.IsInline, attachment.MediaType is "image/png" or "image/jpeg" or "image/gif" or "image/webp", PlainText.IsText(attachment.MediaType, attachment.Name), IsMessage(attachment), IsPdf(attachment)))];

    /// <summary>By its name. A program that calls itself a PDF is none, and what is in the file is looked at when somebody opens it.</summary>
    private static bool IsPdf(MessageAttachment attachment) => attachment.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>Some programs attach a saved message like any other file.</summary>
    private static bool IsMessage(MessageAttachment attachment) => attachment.IsMessage || attachment.Name.EndsWith(".eml", StringComparison.OrdinalIgnoreCase);

    /// <summary>Opens the message a part lies in, which can be attached to another one, and says where in it the part is.</summary>
    private async Task<(Stream Message, string PartId, bool IsSecret)> OpenAroundAsync(PrincipalScope scope, Guid id, string partId, CancellationToken cancellationToken)
    {
        var steps = partId.Split(Inside);
        if (steps.Length > MaxLayers)
        {
            throw new ResourceNotFoundException("attachment");
        }

        var (message, opened) = await ReadOpenedAsync(scope, id, cancellationToken);
        var isSecret = opened.Encryption != EncryptionState.None;
        foreach (var step in steps[..^1])
        {
            await using var around = message;
            (message, opened) = await ExtractAsync(scope, around, step, isSecret, cancellationToken);
            isSecret |= opened.Encryption != EncryptionState.None;
        }

        return (message, steps[^1], isSecret);
    }

    /// <summary>Copies an attached message to a file of its own, because reading it goes back and forth, and opens it if it is protected.</summary>
    private async Task<(Stream Message, OpenedMessage Opened)> ExtractAsync(PrincipalScope scope, Stream around, string partId, bool isSecret, CancellationToken cancellationToken)
    {
        if (reader.Read(around).Attachments.FirstOrDefault(attachment => attachment.PartId == partId) is not { } attachment || !IsMessage(attachment)
            || reader.OpenPart(around, partId) is not { } part)
        {
            throw new ResourceNotFoundException("attachment");
        }

        await using var original = part;
        var copy = CreateBuffer(isSecret);
        try
        {
            await original.CopyToAsync(copy, cancellationToken);
            copy.Position = 0;
        }
        catch
        {
            await copy.DisposeAsync();
            throw;
        }

        return await opener.OpenAsync(scope, copy, cancellationToken);
    }

    public async Task<(Stream Content, EncryptionState Encryption, string? Subject)> OpenReadableAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var (readable, opened) = await ReadOpenedAsync(scope, id, cancellationToken);
        return (readable, opened.Encryption, opened.Subject);
    }

    public async Task<IReadOnlyList<KeyDescription>> FindKeysAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var detail = await lists.FindAsync(scope, id, cancellationToken) ?? throw new ResourceNotFoundException("message");
        await using var raw = await OpenAsync(scope, id, cancellationToken);
        var headers = await RawHeaders.ReadAsync(raw, cancellationToken);
        var (readable, opened) = await ReadOpenedAsync(scope, id, cancellationToken);
        await using (readable)
        {
            return await brought.FindAsync(readable, opened, headers, detail.Summary.From?.Address, cancellationToken);
        }
    }

    public async Task<MessageHeaders> GetHeadersAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var detail = await lists.FindAsync(scope, id, cancellationToken) ?? throw new ResourceNotFoundException("message");
        await using var raw = await OpenAsync(scope, id, cancellationToken);
        return new(await RawHeaders.ReadTextAsync(raw, cancellationToken),
            ListHeaders.ReadAuthentication(await RawHeaders.ReadAsync(raw, cancellationToken), await FindServerNameAsync(scope, detail.Summary.AccountId, cancellationToken)));
    }

    /// <summary>Only what the server of the mailbox itself has noted about a message counts.</summary>
    private async Task<string> FindServerNameAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken) =>
        (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId) is { } account && servers.Find(account.BackEndId) is { } server ? server.Hostname : "";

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
        if (partId == DraftAttachmentDto.WholeMessage)
        {
            return await OpenRawAsync(scope, id, cancellationToken);
        }

        var (raw, last, isSecret) = await OpenAroundAsync(scope, id, partId, cancellationToken);
        try
        {
            var attachment = reader.Read(raw).Attachments.FirstOrDefault(attachment => attachment.PartId == last);
            return attachment is null || reader.OpenPart(raw, last) is not { } part ? throw new ResourceNotFoundException("attachment")
                : new(new OwningStream(part, raw), FileNames.Clean(attachment.Name), isSecret);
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
        var (raw, opened) = await ReadOpenedAsync(scope, id, cancellationToken);
        await using var owned = raw;
        var target = CreateBuffer(opened.Encryption != EncryptionState.None);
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

    /// <summary>
    /// On the disk of the data and not in the directory for temporary files, which is in memory and small in a container. What came encrypted
    /// stays in memory, and there is a limit for its size.
    /// </summary>
    private Stream CreateBuffer(bool isSecret) => isSecret ? new MemoryStream() : files.CreateTemporary();

    /// <summary>The message as it can be read: decrypted if it was encrypted and the key is unlocked.</summary>
    private async Task<(Stream Readable, OpenedMessage Opened)> ReadOpenedAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        await opener.OpenAsync(scope, await OpenAsync(scope, id, cancellationToken), cancellationToken);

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
