using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Cryptography;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Rendering;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Groupware;
using Cowlook.Server.Services.Mail;
using Cowlook.Server.Services.Operations;
using Cowlook.Server.Services.Sync;
using Microsoft.Extensions.Localization;

namespace Cowlook.Server.Services.Compose;

internal sealed partial class DraftService(
    IDraftRepository drafts, IMessageRepository messages, IAccountRepository accounts, ISenderService senders, IMessageContentService contents,
    IQuoteRenderer quotes, IOutgoingHtmlSanitizer sanitizer, IPlainTextConverter plain, ComposeFiles files, StorageGuard storage, DraftCopier copier, IUnitOfWork unitOfWork, IChangeScopeRepository changes,
    ChangePublisher publisher, HostingOptions hosting, IStringLocalizer<QuoteTexts> texts, IInvitationService invitations, IEventService events, ISettingsService settings, SignaturePictures pictures, TimeProvider clock) : IDraftService
{
    /// <summary>The copy in the mailbox follows much sooner if nothing is wrong.</summary>
    private static readonly TimeSpan UsualDelay = TimeSpan.FromMinutes(2);

    private const string EmptyLine = "<div><br></div>";

    public async Task<Draft> CreateAsync(PrincipalScope scope, DraftSeed seed, CancellationToken cancellationToken)
    {
        var options = await senders.GetOptionsAsync(scope, cancellationToken);
        if (seed.MessageId is not { } messageId)
        {
            var proposal = seed.Proposal is { } wanted ? await invitations.ProposeAsync(scope, wanted, cancellationToken) : null;
            var account = proposal?.Account ?? await ChooseAccountAsync(scope, seed, cancellationToken);
            var sender = options.Identities.FirstOrDefault(identity => identity.AccountId == account.AccountId.Value && identity.IsDefault) ?? options.Identities[0];

            // The organiser knows the person by the address that was invited.
            sender = proposal is null || proposal.Attendee.Equals(sender.Address, StringComparison.OrdinalIgnoreCase) ? sender
                : options.Identities.FirstOrDefault(identity => identity.Address.Equals(proposal.Attendee, StringComparison.OrdinalIgnoreCase)) ?? sender with { Address = proposal.Attendee };
            var signature = await FindSignatureAsync(scope, options, account.AccountId, sender.Address, isReply: false, cancellationToken);
            var (messagesToAttach, subject) = await AttachMessagesAsync(scope, seed.AttachedMessageIds ?? [], cancellationToken);
            var attached = await BringAlongAsync(scope, account.AccountId, messagesToAttach, cancellationToken);
            var copy = seed.EventId is { } eventId ? await events.CopyAsync(scope, eventId, seed.OccurrenceKey, cancellationToken) : null;
            var draft = await AddAsync(account, "new", null, null, [], new(sender.DisplayName, sender.Address),
                proposal is not null ? [proposal.Organizer] : [.. (seed.To ?? []).Select(address => new RemoteAddress(address.Name, address.Address))], [], seed.Subject ?? subject,
                (string.IsNullOrWhiteSpace(seed.Text) ? "" : plain.ToHtml(seed.Text)) + await FirstLineAsync(scope, seed, cancellationToken) + (signature is null ? "" : $"{EmptyLine}{Mark(signature, seed)}"), 0, attached, null, null, cancellationToken, isPlainText: seed.IsPlainText, proposal: proposal?.Text, signs: seed.Signs);
            if (copy is null)
            {
                return draft;
            }

            await using (copy.Content)
            {
                await AddFileAsync(scope, draft.Id, copy.Name, "text/calendar", isInline: false, copy.Content, cancellationToken);
            }

            return await GetAsync(scope, draft.Id, cancellationToken);
        }

        var original = await messages.FindDetailAsync(scope, new(messageId), cancellationToken) ?? throw new ResourceNotFoundException("message");
        return seed.Mode == "open" ? await OpenAsync(scope, original, cancellationToken)
            : seed.Mode == "asNew" ? await RepeatAsync(scope, original, options, cancellationToken) : await AnswerAsync(scope, seed, original, options, cancellationToken);
    }

    public async Task<IReadOnlyList<Draft>> ListAsync(PrincipalScope scope, bool onlyHere, CancellationToken cancellationToken) =>
        [.. (await drafts.ListAsync(scope, cancellationToken)).Select(draft => ToContract(draft)).Where(draft => !onlyHere || draft.IsOnlyHere)];

    public async Task<Draft> GetAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) => ToContract(await RequireAsync(scope, id, cancellationToken));

    public async Task<CleanedText> CleanAsync(PrincipalScope scope, TextCleanRequest request, CancellationToken cancellationToken)
    {
        var draft = request.DraftId is { } id ? await RequireAsync(scope, id, cancellationToken) : null;
        var result = Sanitize(request.Html, draft?.Attachments ?? [], SignaturePictures.ContentIdOf).OrRefuse();
        var html = SignaturePictures.Show(result.Html);
        return new(draft is null ? html : ShowPictures(html, draft.Id), result.Removed);
    }

    public async Task<string> KeepPicturesAsync(PrincipalScope scope, string html, CancellationToken cancellationToken)
    {
        var kept = new Dictionary<string, string>();
        foreach (var address in PictureOfDraft().Matches(html).Select(match => (match.Value, Draft: Guid.Parse(match.Groups[1].Value), Picture: Guid.Parse(match.Groups[2].Value))).Distinct())
        {
            try
            {
                var file = await OpenFileAsync(scope, address.Draft, address.Picture, cancellationToken);
                await using var content = file.Content;
                kept[address.Value] = (await pictures.AddAsync(scope, file.Name, content, cancellationToken)).Url!;
            }
            catch (ResourceNotFoundException)
            {
                // The message is gone, and its pictures with it.
            }
        }

        return kept.Count == 0 ? html : PictureOfDraft().Replace(html, match => kept.GetValueOrDefault(match.Value, match.Value));
    }

    public async Task<Draft?> SaveAsync(PrincipalScope scope, Guid id, DraftContent content, string? etag, CancellationToken cancellationToken)
    {
        var draft = await RequireAsync(scope, id, cancellationToken);
        RefuseIfLocked(draft);

        if (etag is not null && etag != EtagOf(draft))
        {
            return null;
        }

        var account = new AccountScope(scope.PrincipalId, draft.AccountId);
        var taken = content.IsPlainText ? [] : await TakePicturesAsync(account, id, content.Html, draft.Attachments, cancellationToken);
        draft = draft with { Attachments = [.. draft.Attachments, .. taken] };
        var changed = draft with
        {
            From = ToAddress(content.From),
            To = [.. content.To.Select(ToAddress)],
            Cc = [.. content.Cc.Select(ToAddress)],
            Bcc = [.. content.Bcc.Select(ToAddress)],
            Subject = content.Subject,
            Html = Clean(content.Html, draft.Attachments, content.IsPlainText, id),
            IsPlainText = content.IsPlainText,
            RequestsReceipt = content.RequestsReceipt,
            Signs = content.Signs,
            Encrypts = content.Encrypts,
            ReplyTo = [.. (content.ReplyTo ?? []).Select(ToAddress)],
            Importance = content.Importance switch { "high" => 1, "low" => -1, _ => 0 },
            Revision = draft.Revision + 1,
            UpdatedAt = clock.GetUtcNow()
        };
        if (content.AccountId is { } wanted && wanted != draft.AccountId.Value)
        {
            return await MoveAsync(account, await FindAccountAsync(scope, wanted, cancellationToken), draft, changed, cancellationToken);
        }

        if (await StoreAsync(account, async change =>
        {
            if (!await drafts.UpdateAsync(account, changed, draft.Revision, expectedLock: null, change, cancellationToken))
            {
                return false;
            }

            foreach (var picture in taken)
            {
                drafts.AddAttachment(account, id, picture);
            }

            return true;
        }, cancellationToken))
        {
            return ToContract(changed);
        }

        RefuseIfLocked(await RequireAsync(scope, id, cancellationToken));
        return null;
    }

    /// <summary>
    /// The message leaves from another account now. The draft and its files belong to one account each, so they are made anew there, and the
    /// copy in the old mailbox goes.
    /// </summary>
    /// <returns>Null if somebody else has changed the draft meanwhile.</returns>
    private async Task<Draft?> MoveAsync(AccountScope from, AccountScope to, DraftDto before, DraftDto changed, CancellationToken cancellationToken)
    {
        var scope = new PrincipalScope(from.PrincipalId);
        var attachments = await BringAlongAsync(scope, to.AccountId, changed.Attachments, cancellationToken);
        var moved = changed with { AccountId = to.AccountId, Copy = null, Attachments = attachments };
        var isMoved = false;
        try
        {
            foreach (var attachment in before.Attachments.Where(attachment => attachment.SourceId is null))
            {
                await using var source = ComposeFiles.Open(files.PathOfAttachment(from.AccountId, attachment.Id));
                await using var target = ComposeFiles.Create(files.PathOfAttachment(to.AccountId, attachment.Id));
                await source.CopyToAsync(target, cancellationToken);
            }

            await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
            {
                // Always in the same order, so that two moves in opposite directions do not wait for each other.
                var change = 0L;
                foreach (var account in new[] { from, to }.OrderBy(account => account.AccountId.Value))
                {
                    var next = await changes.AdvanceAsync(account, StateTypes.Draft, cancellationToken);
                    change = account == to ? next : change;
                }

                if (await drafts.FindAsync(scope, before.Id, cancellationToken) is not { LockedBy: null } now || now.Revision != before.Revision || now.AccountId != before.AccountId)
                {
                    return null;
                }

                await drafts.DeleteAsync(from, before.Id, cancellationToken);
                drafts.Add(to, moved, change);
                await transaction.CommitAsync(cancellationToken);
                isMoved = true;
            }
        }
        catch (FileNotFoundException)
        {
            throw new RequestRefusedException(ProblemCodes.AttachmentUnavailable);
        }
        finally
        {
            if (!isMoved)
            {
                copier.DeleteFiles(moved);
            }
        }

        copier.Discard(from, before);
        await publisher.PublishAsync(from, [StateTypes.Draft], null, null, cancellationToken);
        await publisher.PublishAsync(to, [StateTypes.Draft], null, null, cancellationToken);
        return ToContract(moved);
    }

    /// <summary>
    /// Files that are still parts of messages of another account. The worker that sends sees one account only, so they are copied.
    /// </summary>
    private async Task<IReadOnlyList<DraftAttachmentDto>> BringAlongAsync(PrincipalScope scope, AccountId account, IReadOnlyList<DraftAttachmentDto> attachments, CancellationToken cancellationToken)
    {
        MessageId[] sources = [.. attachments.Select(attachment => attachment.SourceId).OfType<MessageId>().Distinct()];
        var foreign = sources.Length == 0 ? [] : (await messages.ListAsync(scope, sources, cancellationToken)).Where(message => message.AccountId != account).Select(message => message.Id).ToHashSet();
        if (foreign.Count == 0)
        {
            return attachments;
        }

        var kept = (await KeepFilesAsync(scope, new(scope.PrincipalId, account), [.. attachments.Where(attachment => attachment.SourceId is { } source && foreign.Contains(source))], cancellationToken))
            .ToDictionary(attachment => attachment.Id);
        return [.. attachments.Select(attachment => kept.GetValueOrDefault(attachment.Id) ?? attachment)];
    }

    private async Task<AccountScope> ChooseAccountAsync(PrincipalScope scope, DraftSeed seed, CancellationToken cancellationToken)
    {
        if (seed.AccountId is { } wanted)
        {
            return await FindAccountAsync(scope, wanted, cancellationToken);
        }

        var known = await accounts.ListAsync(scope, cancellationToken);
        return seed.AttachedMessageIds is [var first, ..] && await messages.ListAsync(scope, [new(first)], cancellationToken) is [var message]
            ? known.First(account => account.Id == message.AccountId).Scope : known.First(account => account.IsPrimary).Scope;
    }

    private async Task<AccountScope> FindAccountAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == id)?.Scope ?? throw new ResourceNotFoundException("account");

    public async Task DeleteAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        if (await drafts.FindAsync(scope, id, cancellationToken) is not { } draft)
        {
            return;
        }

        RefuseIfLocked(draft);

        var account = new AccountScope(scope.PrincipalId, draft.AccountId);
        await StoreAsync(account, async _ =>
        {
            await RefuseIfSentAsync(scope, id, cancellationToken);
            await drafts.DeleteAsync(account, id, cancellationToken);
            return true;
        }, cancellationToken);
        if (draft.Revision == 1)
        {
            // Nobody has changed anything. What it was made from is the message of another program, and it stays.
            copier.DeleteFiles(draft);
        }
        else
        {
            copier.Discard(account, draft);
        }
    }

    public async Task<DraftAttachment> AddFileAsync(
        PrincipalScope scope, Guid id, string name, string? mediaType, bool isInline, Stream content, CancellationToken cancellationToken)
    {
        var draft = await RequireAsync(scope, id, cancellationToken);
        var account = new AccountScope(scope.PrincipalId, draft.AccountId);
        RefuseIfLocked(draft);
        if (draft.Attachments.Count >= DraftLimits.MaxAttachments)
        {
            throw new RequestRefusedException(ProblemCodes.LimitExceeded);
        }

        if (storage.Check() == StorageLevel.Critical)
        {
            throw new RequestRefusedException(ProblemCodes.StorageLow);
        }

        var attachmentId = Guid.CreateVersion7();
        var path = files.PathOfAttachment(draft.AccountId, attachmentId);
        try
        {
            long size;
            string? image;
            await using (var file = ComposeFiles.Create(path))
            {
                await content.CopyToAsync(file, cancellationToken);
                size = file.Length;
                file.Position = 0;
                var start = new byte[RasterImage.SignatureLength];
                image = RasterImage.Detect(start.AsSpan(0, await file.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, cancellationToken)));
            }

            // Only a real picture can stand in the text. Everything else is a file beside it.
            var attachment = new DraftAttachmentDto(attachmentId, FileNames.Clean(name), image ?? CleanType(mediaType), size, isInline && image is not null ? ContentIdOf(attachmentId) : null);
            await StoreAsync(account, async _ =>
            {
                await RefuseIfSentAsync(scope, id, cancellationToken);
                drafts.AddAttachment(account, id, attachment);
                return true;
            }, cancellationToken);
            return ToContract(id, attachment);
        }
        catch
        {
            ComposeFiles.Delete(path);
            throw;
        }
    }

    public async Task<DraftAttachmentList> AttachAsync(PrincipalScope scope, Guid id, IReadOnlyList<Guid> messageIds, CancellationToken cancellationToken)
    {
        var draft = await RequireAsync(scope, id, cancellationToken);
        var account = new AccountScope(scope.PrincipalId, draft.AccountId);
        RefuseIfLocked(draft);

        // The same message twice is one too many. Somebody has dropped it once more.
        var known = draft.Attachments.Where(attachment => attachment.SourcePart == DraftAttachmentDto.WholeMessage).Select(attachment => attachment.SourceId?.Value).ToHashSet();
        var wanted = messageIds.Where(message => !known.Contains(message)).Distinct().ToArray();
        if (draft.Attachments.Count + wanted.Length > DraftLimits.MaxAttachments)
        {
            throw new RequestRefusedException(ProblemCodes.LimitExceeded);
        }

        var names = draft.Attachments.Select(attachment => attachment.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var files = await BringAlongAsync(scope, account.AccountId, [.. (await AttachMessagesAsync(scope, wanted, cancellationToken)).Files.Select(file => file with { Name = FileNames.MakeUnique(file.Name, names) })], cancellationToken);
        await StoreAsync(account, async _ =>
        {
            await RefuseIfSentAsync(scope, id, cancellationToken);
            foreach (var file in files)
            {
                drafts.AddAttachment(account, id, file);
            }

            return true;
        }, cancellationToken);
        return new([.. files.Select(file => ToContract(id, file))]);
    }

    public async Task DeleteFileAsync(PrincipalScope scope, Guid id, Guid attachmentId, CancellationToken cancellationToken)
    {
        if (await drafts.FindAsync(scope, id, cancellationToken) is not { } draft)
        {
            return;
        }

        RefuseIfLocked(draft);
        var account = new AccountScope(scope.PrincipalId, draft.AccountId);
        await StoreAsync(account, async _ =>
        {
            await RefuseIfSentAsync(scope, id, cancellationToken);
            await drafts.DeleteAttachmentAsync(account, id, attachmentId, cancellationToken);
            return true;
        }, cancellationToken);
        ComposeFiles.Delete(files.PathOfAttachment(draft.AccountId, attachmentId));
    }

    public async Task<MessageFile> OpenFileAsync(PrincipalScope scope, Guid id, Guid attachmentId, CancellationToken cancellationToken)
    {
        var draft = await RequireAsync(scope, id, cancellationToken);
        var attachment = draft.Attachments.FirstOrDefault(attachment => attachment.Id == attachmentId) ?? throw new ResourceNotFoundException("attachment");
        return attachment is { SourceId: { } source, SourcePart: { } part }
            ? await contents.OpenPartAsync(scope, source.Value, part, cancellationToken)
            : File.Exists(files.PathOfAttachment(draft.AccountId, attachmentId)) ? new(ComposeFiles.Open(files.PathOfAttachment(draft.AccountId, attachmentId)), attachment.Name) : throw new ResourceNotFoundException("attachment");
    }

    public async Task StoreCopyAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        if (await drafts.FindAsync(scope, id, cancellationToken) is { LockedBy: null, Revision: > 1 } draft && draft.Copy?.Revision != draft.Revision)
        {
            await copier.StoreAsync(new(scope.PrincipalId, draft.AccountId), id, cancellationToken);
        }
    }

    /// <summary>For the inside of a transaction: somebody may have sent the draft since it was read.</summary>
    private async Task RefuseIfSentAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        if (await drafts.FindAsync(scope, id, cancellationToken) is { } draft)
        {
            RefuseIfLocked(draft);
        }
    }

    private static void RefuseIfLocked(DraftDto draft)
    {
        if (draft.LockedBy is not null)
        {
            throw new RequestRefusedException(ProblemCodes.DraftLocked);
        }
    }

    private static string EtagOf(DraftDto draft) => string.Create(CultureInfo.InvariantCulture, $"\"{draft.Revision}\"");

    private static string ContentIdOf(Guid attachment) => $"{attachment:N}@cowlook";

    private static string AddressOf(Guid draft, Guid attachment) => $"/{Routes.ApiPrefix}/images/drafts/{draft}/{attachment}";

    private static RemoteAddress ToAddress(MailAddress address) => new(string.IsNullOrWhiteSpace(address.Name) ? null : address.Name.Trim(), address.Address.Trim());

    private static string CleanType(string? mediaType) => mediaType is { Length: > 0 and <= 127 } && MediaType().IsMatch(mediaType) ? mediaType.ToLowerInvariant() : "application/octet-stream";

    private static string Wrap(string signature) => $"<div class=\"cowlook-signature\">{signature}</div>";

    private static DraftAttachment ToContract(Guid draft, DraftAttachmentDto attachment) => new(attachment.Id, attachment.Name, attachment.MediaType, attachment.Size,
        attachment.ContentId is not null, attachment.ContentId is null ? null : AddressOf(draft, attachment.Id));

    /// <summary>A text has no place for pictures. Those of the person become files beside it, and those of a quoted message are left out.</summary>
    internal static IEnumerable<DraftAttachmentDto> FilesOf(DraftDto draft) => !draft.IsPlainText ? draft.Attachments
        : draft.Attachments.Where(attachment => attachment.ContentId is null || attachment is { SourceId: null, SourcePart: not DraftAttachmentDto.OfSignature }).Select(attachment => attachment with { ContentId = null });

    private static string ShowPictures(string html, Guid draft) =>
        ContentReference().Replace(html, match => Guid.TryParseExact(match.Groups[1].Value, "N", out var id) ? AddressOf(draft, id) : "");

    private Draft ToContract(DraftDto draft, string? addressToCheck = null) => new(draft.Id, draft.AccountId.Value, EtagOf(draft), draft.Mode, draft.SourceId?.Value,
        draft.From.ToAddress(), draft.To.ToAddresses(), draft.Cc.ToAddresses(), draft.Bcc.ToAddresses(), draft.Subject,
        ShowPictures(draft.Html, draft.Id),
        MessageMapping.ToImportance(draft.Importance), [.. FilesOf(draft).Select(attachment => ToContract(draft.Id, attachment))], draft.UpdatedAt, draft.LockedBy, addressToCheck, draft.IsPlainText,
        IsOnlyHere: draft is { Revision: > 1, LockedBy: null } && draft.Copy?.Revision != draft.Revision && draft.UpdatedAt < clock.GetUtcNow() - UsualDelay, HasProposal: draft.Proposal is not null, RequestsReceipt: draft.RequestsReceipt,
        Signs: draft.Signs, Encrypts: draft.Encrypts, ReplyTo: draft.ReplyTo.ToAddresses());

    private async Task<Draft> AnswerAsync(PrincipalScope scope, DraftSeed seed, MessageDetailDto original, SenderOptions options, CancellationToken cancellationToken)
    {
        var mode = seed.Mode;
        var account = new AccountScope(scope.PrincipalId, original.Message.AccountId);
        var id = Guid.CreateVersion7();
        var raw = await contents.OpenRawAsync(scope, original.Message.Id.Value, cancellationToken);
        await using var source = raw.Content;
        var headers = await RawHeaders.ReadAsync(source, cancellationToken);
        var mailbox = (await accounts.ListAsync(scope, cancellationToken)).Single(item => item.Id == account.AccountId).Address;
        var own = options.Identities.Where(identity => identity.AccountId == account.AccountId.Value && !identity.IsHidden && !AddressPattern.IsPattern(identity.Address)).OrderByDescending(identity => identity.IsDefault).ToArray();

        // What came encrypted is quoted only in an answer that will be encrypted as well. A closed message quotes nothing.
        var (readable, encryption, subject) = await contents.OpenReadableAsync(scope, original.Message.Id.Value, cancellationToken);
        await using var readableSource = readable;
        var isSecret = encryption != EncryptionState.None;
        original = WithSubject(original, subject);
        var plan = ReplyPlan.Create(mode, original, [.. own.Select(identity => identity.Address)], mailbox, FindDelivery(headers, mailbox));
        var sender = own.FirstOrDefault(identity => identity.Address.Equals(plan.From, StringComparison.OrdinalIgnoreCase)) ?? own[0];
        var profile = FindProfile(options, account.AccountId, sender.Address) ?? own[0];

        // Pictures of the original become attachments of the answer. Only then can the mail that leaves show them.
        var pictures = new List<DraftAttachmentDto>();
        var quote = quotes.RenderQuote(readable, new QuoteOptions
        {
            Rendition = QuoteRendition.Editor,
            Header = CreateHeader(original, seed),
            InlineImageUrl = image =>
            {
                var picture = new DraftAttachmentDto(Guid.CreateVersion7(), "image", image.MediaType, 0, null, original.Message.Id, image.PartId);
                pictures.Add(picture with { ContentId = ContentIdOf(picture.Id) });
                return AddressOf(id, picture.Id);
            }
        });
        var attachments = new List<DraftAttachmentDto>(pictures);
        if (mode == "forward")
        {
            // A message nobody can open here goes on as it came. The files of one that was opened stay where they are until this one is built.
            var body = await contents.GetBodyAsync(scope, original.Message.Id.Value, showRemote: false, asText: false, cancellationToken);
            attachments.AddRange(isSecret && encryption != EncryptionState.Opened ? (await AttachMessagesAsync(scope, [original.Message.Id.Value], cancellationToken)).Files : ListFiles(body, original));
        }

        attachments.AddRange(await BringAlongAsync(scope, account.AccountId, (await AttachMessagesAsync(scope, seed.AttachedMessageIds ?? [], cancellationToken)).Files, cancellationToken));
        var signature = await FindSignatureAsync(scope, options, account.AccountId, sender.Address, isReply: true, cancellationToken);
        var references = original.References.Append(original.InternetMessageId).OfType<string>().TakeLast(50).ToArray();
        return await AddAsync(account, mode, original.Message.Id, original.InternetMessageId, references, new(sender.DisplayName ?? profile.DisplayName, sender.Address), plan.To, plan.Cc, plan.Subject,
            $"{await FirstLineAsync(scope, seed, cancellationToken)}{(signature is null ? "" : EmptyLine + Mark(signature, seed))}{EmptyLine}{(seed.IsPlainText ? plain.ToHtml(quote.Text) : quote.Html)}", 0, attachments, id, plan.AddressToCheck, cancellationToken, isPlainText: seed.IsPlainText,
            signs: seed.Signs, encrypts: encryption == EncryptionState.Opened);
    }

    /// <summary>Messages as files. They are read when the new message is built, so nothing is stored twice.</summary>
    /// <returns>The files, and what the new message is about if there is only one.</returns>
    private async Task<(IReadOnlyList<DraftAttachmentDto> Files, string Subject)> AttachMessagesAsync(PrincipalScope scope, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return ([], "");
        }

        var found = (await messages.ListAsync(scope, [.. ids.Distinct().Select(id => new MessageId(id))], cancellationToken)).ToDictionary(message => message.Id.Value);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<DraftAttachmentDto> files =
        [
            .. ids.Distinct().Select(id => found.GetValueOrDefault(id) ?? throw new ResourceNotFoundException("message")).Select(message => new DraftAttachmentDto(
                Guid.CreateVersion7(), FileNames.MakeUnique(FileNames.Clean($"{(string.IsNullOrWhiteSpace(message.Subject) ? "message" : message.Subject)}.eml"), names), "message/rfc822", message.Size, null,
                message.Id, DraftAttachmentDto.WholeMessage))
        ];
        return (files, files.Count == 1 ? ReplyPlan.ForwardSubject(found[ids[0]].Subject ?? "") : "");
    }

    /// <summary>The same message as a new one, with its recipients, its text and its files. It answers nothing and leaves from an own address.</summary>
    private async Task<Draft> RepeatAsync(PrincipalScope scope, MessageDetailDto original, SenderOptions options, CancellationToken cancellationToken)
    {
        var (account, id) = (new AccountScope(scope.PrincipalId, original.Message.AccountId), Guid.CreateVersion7());
        var own = options.Identities.Where(identity => identity.AccountId == account.AccountId.Value && !identity.IsHidden && !AddressPattern.IsPattern(identity.Address)).OrderByDescending(identity => identity.IsDefault).ToArray();
        var sender = own.FirstOrDefault(identity => identity.Address.Equals(original.Message.From?.Address, StringComparison.OrdinalIgnoreCase)) ?? own[0];
        var (readable, encryption, subject) = await contents.OpenReadableAsync(scope, original.Message.Id.Value, cancellationToken);
        await using var source = readable;
        original = WithSubject(original, subject);
        var (html, pictures) = ReadForEditor(readable, original, id);
        var body = await contents.GetBodyAsync(scope, original.Message.Id.Value, showRemote: false, asText: false, cancellationToken);

        // The files stay where they are until this one is built, as when a message is forwarded. One nobody can open here goes along whole.
        var files = encryption is EncryptionState.None or EncryptionState.Opened ? ListFiles(body, original) : (await AttachMessagesAsync(scope, [original.Message.Id.Value], cancellationToken)).Files;
        return await AddAsync(account, "new", null, null, [], new(sender.DisplayName, sender.Address), original.To, original.Cc, original.Message.Subject ?? "", html, original.Message.Importance, [.. files, .. pictures], id, null,
            cancellationToken, bcc: original.Bcc, encrypts: encryption == EncryptionState.Opened);
    }

    /// <param name="subject">The one the sender has protected, if there is another one for everybody else.</param>
    private static MessageDetailDto WithSubject(MessageDetailDto original, string? subject) => subject is null ? original : original with { Message = original.Message with { Subject = subject } };

    /// <summary>The text of a message as the editor takes it, and its pictures, which become attachments of the draft.</summary>
    private (string Html, IReadOnlyList<DraftAttachmentDto> Pictures) ReadForEditor(Stream message, MessageDetailDto original, Guid draftId)
    {
        var pictures = new List<DraftAttachmentDto>();
        var quote = quotes.RenderQuote(message, new QuoteOptions
        {
            Rendition = QuoteRendition.Editor,
            InlineImageUrl = image =>
            {
                var picture = new DraftAttachmentDto(Guid.CreateVersion7(), "image", image.MediaType, 0, null, original.Message.Id, image.PartId);
                pictures.Add(picture with { ContentId = ContentIdOf(picture.Id) });
                return AddressOf(draftId, picture.Id);
            }
        });
        return (QuoteElement().Replace(quote.Html, "$1"), pictures);
    }

    private static Identity? FindProfile(SenderOptions options, AccountId account, string address) =>
        AddressPattern.Choose(options.Identities.Where(identity => identity.AccountId == account.Value), identity => (identity.Address, identity.Origin), address);

    private async Task<string?> FindSignatureAsync(PrincipalScope scope, SenderOptions options, AccountId account, string address, bool isReply, CancellationToken cancellationToken) =>
        options.ChooseSignature(account.Value, FindProfile(options, account, address), isReply, (await settings.GetAsync(scope, cancellationToken)).Values.Mail.Compose.Signatures)?.Html;

    /// <summary>Where somebody begins to write, in the letters they have chosen. The browser keeps them in the lines that follow.</summary>
    private async Task<string> FirstLineAsync(PrincipalScope scope, DraftSeed seed, CancellationToken cancellationToken)
    {
        var chosen = seed.IsPlainText ? null : (await settings.GetAsync(scope, cancellationToken)).Values.Mail.Compose;
        var family = chosen?.Font switch { "sans" => "Arial, Helvetica, sans-serif", "serif" => "Georgia, 'Times New Roman', serif", "mono" => "Consolas, 'Courier New', monospace", _ => null };
        string[] styles = [.. family is null ? Array.Empty<string>() : [$"font-family: {family}"], .. chosen is { FontSize: > 0 } ? [$"font-size: {chosen.FontSize}pt"] : Array.Empty<string>()];
        return styles.Length == 0 ? EmptyLine : $"<div style=\"{string.Join("; ", styles)}\"><br></div>";
    }

    private static IReadOnlyList<DraftAttachmentDto> ListFiles(MessageBody body, MessageDetailDto original) => [.. body.Attachments.Where(attachment => !attachment.IsInline)
        .Select(attachment => new DraftAttachmentDto(Guid.CreateVersion7(), attachment.Name, attachment.MediaType, attachment.Size, null, original.Message.Id, attachment.PartId))];

    /// <summary>Continues a message of the Drafts folder: cowlook's own draft if it is one, otherwise a new one made from it.</summary>
    private async Task<Draft> OpenAsync(PrincipalScope scope, MessageDetailDto original, CancellationToken cancellationToken)
    {
        if (Guid.TryParse(original.DraftKey?.Split('.')[0], out var known) && await drafts.FindAsync(scope, known, cancellationToken) is { } existing)
        {
            return ToContract(existing);
        }

        var account = new AccountScope(scope.PrincipalId, original.Message.AccountId);
        var target = (await messages.ListTargetsAsync(scope, [original.Message.Id], cancellationToken)).Single();
        var id = Guid.CreateVersion7();
        var raw = await contents.OpenRawAsync(scope, original.Message.Id.Value, cancellationToken);
        await using var source = raw.Content;
        var (html, pictures) = ReadForEditor(source, original, id);
        var body = await contents.GetBodyAsync(scope, original.Message.Id.Value, showRemote: false, asText: false, cancellationToken);

        // An encrypted draft of another program is kept whole, as a file, because the copy of this one takes its place.
        IEnumerable<DraftAttachmentDto> parts = body.Info.Protection is { Encryption: not "none" } ? (await AttachMessagesAsync(scope, [original.Message.Id.Value], cancellationToken)).Files
            : ListFiles(body, original);
        var attachments = await KeepFilesAsync(scope, account, [.. parts, .. pictures], cancellationToken);
        return await AddAsync(account, "edit", null, null, original.References, original.Message.From ?? new(null, ""), original.To, original.Cc, original.Message.Subject ?? "",
            html, original.Message.Importance, attachments, id, null, cancellationToken,
            new(target.Path, target.UidValidity, target.Uid, Revision: 1), original.Bcc, replyTo: await FindOwnReplyToAsync(scope, original, cancellationToken));
    }

    /// <summary>Where answers go, unless that is what the sender always has. The next version would otherwise keep it when somebody changes the sender.</summary>
    private async Task<IReadOnlyList<RemoteAddress>> FindOwnReplyToAsync(PrincipalScope scope, MessageDetailDto original, CancellationToken cancellationToken)
    {
        var usual = (await senders.GetOptionsAsync(scope, cancellationToken)).Identities.Where(identity => identity.AccountId == original.Message.AccountId.Value).Select(identity => identity.ReplyTo)
            .Append(original.Message.From?.Address).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        return original.ReplyTo.All(address => usual.Contains(address.Address)) ? [] : original.ReplyTo;
    }

    /// <summary>The first copy of the draft takes the place of the original, so what is in there has to be kept as files.</summary>
    private async Task<IReadOnlyList<DraftAttachmentDto>> KeepFilesAsync(
        PrincipalScope scope, AccountScope account, IReadOnlyList<DraftAttachmentDto> attachments, CancellationToken cancellationToken)
    {
        if (attachments.Count != 0 && storage.Check() == StorageLevel.Critical)
        {
            throw new RequestRefusedException(ProblemCodes.StorageLow);
        }

        var kept = new List<DraftAttachmentDto>();
        try
        {
            foreach (var attachment in attachments)
            {
                var part = await contents.OpenPartAsync(scope, attachment.SourceId!.Value.Value, attachment.SourcePart!, cancellationToken);
                await using var content = part.Content;
                await using var file = ComposeFiles.Create(files.PathOfAttachment(account.AccountId, attachment.Id));
                kept.Add(attachment with { SourceId = null, SourcePart = null });
                await content.CopyToAsync(file, cancellationToken);
                kept[^1] = kept[^1] with { Size = file.Length };
            }

            return kept;
        }
        catch
        {
            kept.ForEach(attachment => ComposeFiles.Delete(files.PathOfAttachment(account.AccountId, attachment.Id)));
            throw;
        }
    }

    private async Task<Draft> AddAsync(AccountScope account, string mode, MessageId? source, string? inReplyTo, IReadOnlyList<string> references, RemoteAddress from,
        IReadOnlyList<RemoteAddress> to, IReadOnlyList<RemoteAddress> cc, string subject, string html, int importance, IReadOnlyList<DraftAttachmentDto> attachments, Guid? id,
        string? addressToCheck, CancellationToken cancellationToken, DraftCopyDto? copy = null, IReadOnlyList<RemoteAddress>? bcc = null, bool isPlainText = false, string? proposal = null,
        bool signs = false, bool encrypts = false, IReadOnlyList<RemoteAddress>? replyTo = null)
    {
        var now = clock.GetUtcNow();
        var known = id ?? Guid.CreateVersion7();
        attachments = isPlainText ? attachments : [.. attachments, .. await TakePicturesAsync(account, known, html, attachments, cancellationToken)];
        var draft = new DraftDto(known, account.AccountId, mode, source, inReplyTo, references, from, to, cc, bcc ?? [], subject,
            CleanOrSimplify(html, attachments, isPlainText, known), importance, Revision: 1, LockedBy: null, copy, CreatedAt: now, UpdatedAt: now, attachments, isPlainText, proposal, Signs: signs, Encrypts: encrypts) { ReplyTo = replyTo ?? [] };
        await StoreAsync(account, change =>
        {
            drafts.Add(account, draft, change);
            return Task.FromResult(true);
        }, cancellationToken);
        return ToContract(draft, addressToCheck);
    }

    /// <summary>Without formatting, a signature is told apart by the line above it, as it is the custom.</summary>
    private static string Mark(string signature, DraftSeed seed) => seed.IsPlainText ? $"<div>--&nbsp;</div>{Wrap(signature)}" : Wrap(signature);

    /// <summary>A text has one block for each line and nothing else, whatever the editor has made of it.</summary>
    private string Clean(string html, IReadOnlyList<DraftAttachmentDto> attachments, bool isPlainText, Guid draft)
    {
        var clean = Sanitize(html, attachments, picture => ContentIdOf(CopyOf(draft, picture), attachments)).OrRefuse().Html;
        return isPlainText ? plain.ToHtml(plain.ToText(clean)) : clean;
    }

    /// <summary>For a new draft. A message that is answered can be more than the editor takes, and then its words have to do.</summary>
    private string CleanOrSimplify(string html, IReadOnlyList<DraftAttachmentDto> attachments, bool isPlainText, Guid draft) =>
        Sanitize(html, attachments, _ => null) is { State: not RenderState.Ok } ? plain.ToHtml(plain.ToText(html)) : Clean(html, attachments, isPlainText, draft);

    /// <summary>Only what a mail may contain is stored. Addresses of pictures become references to the attachments.</summary>
    /// <param name="ofSignature">What stands for a picture of a signature or a template, or null to leave it out.</param>
    private OutgoingHtml Sanitize(string html, IReadOnlyList<DraftAttachmentDto> attachments, Func<Guid, string?> ofSignature) => sanitizer.Sanitize(html, new OutgoingHtmlOptions
    {
        PublicUrls = hosting.Urls,
        ContentIdOf = address => PictureAddress().Match(address) is { Success: true } match && Guid.TryParse(match.Groups[1].Value, out var id) ? ContentIdOf(id, attachments)
            : SignaturePictures.Find(address) is { } picture ? ofSignature(picture) : null
    });

    private static string? ContentIdOf(Guid id, IReadOnlyList<DraftAttachmentDto> attachments) => attachments.FirstOrDefault(attachment => attachment.Id == id)?.ContentId;

    /// <summary>
    /// The editor goes on naming the picture of a signature as the signature does, also after the draft was saved. So the id of the copy
    /// follows from both, and the same picture is not copied with every version.
    /// </summary>
    private static Guid CopyOf(Guid draft, Guid picture)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData([.. draft.ToByteArray(), .. picture.ToByteArray()], hash);
        return new(hash[..16]);
    }

    /// <summary>Copies the pictures of signatures and templates that are new in a text.</summary>
    private async Task<IReadOnlyList<DraftAttachmentDto>> TakePicturesAsync(AccountScope account, Guid draft, string html, IReadOnlyList<DraftAttachmentDto> known, CancellationToken cancellationToken)
    {
        var taken = new List<DraftAttachmentDto>();
        foreach (var picture in SignaturePictures.FindAll(html).Where(picture => known.All(attachment => attachment.Id != CopyOf(draft, picture))).Take(DraftLimits.MaxAttachments))
        {
            if (await pictures.FindAsync(new(account.PrincipalId), picture, cancellationToken) is { } stored)
            {
                var id = CopyOf(draft, picture);
                await ComposeFiles.WriteAsync(files.PathOfAttachment(account.AccountId, id), stored.Content, cancellationToken);
                taken.Add(new(id, "image", stored.MediaType, stored.Content.Length, ContentIdOf(id), SourcePart: DraftAttachmentDto.OfSignature));
            }
        }

        return taken;
    }

    /// <summary>In the language and the time of the person who answers. The browser knows both, the server does not.</summary>
    private QuoteHeaderLine[] CreateHeader(MessageDetailDto original, DraftSeed seed)
    {
        static string People(IEnumerable<RemoteAddress> people) => string.Join("; ", people.Select(person => person.Name is null ? person.Address : $"{person.Name} <{person.Address}>"));
        var time = original.Message.SentAt ?? original.Message.ReceivedAt;
        time = seed.TimeZone is { } name && TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone) ? TimeZoneInfo.ConvertTime(time, zone) : time;
        return PersonLanguage.Use<QuoteHeaderLine[]>(seed.Language, culture =>
        [
            .. new[]
            {
                new QuoteHeaderLine(texts["From"], original.Message.From is { } from ? People([from]) : ""),
                new(texts["Sent"], time.ToString("f", culture)),
                new(texts["To"], People(original.To)),
                new(texts["Cc"], People(original.Cc)),
                new(texts["Subject"], original.Message.Subject ?? "")
            }.Where(line => line.Value.Length != 0)
        ]);
    }

    /// <summary>
    /// The address the message was sent to, if the server's own marks prove that it was delivered to this mailbox and not copied in
    /// from elsewhere (architecture/07, section 7).
    /// </summary>
    internal static string? FindDelivery(IReadOnlyDictionary<string, string> headers, string mailbox)
    {
        var delivered = headers.GetValueOrDefault("Delivered-To")?.Trim('<', '>');
        var original = headers.GetValueOrDefault("X-Original-To")?.Trim('<', '>');
        return original is not null && delivered is not null && AddressPattern.WithoutTag(delivered).Equals(mailbox, StringComparison.OrdinalIgnoreCase)
            && AddressPattern.IsAddress(original) ? original : null;
    }

    private async Task<bool> StoreAsync(AccountScope account, Func<long, Task<bool>> work, CancellationToken cancellationToken)
    {
        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            if (!await work(await changes.AdvanceAsync(account, StateTypes.Draft, cancellationToken)))
            {
                return false;
            }

            await transaction.CommitAsync(cancellationToken);
        }

        await publisher.PublishAsync(account, [StateTypes.Draft], null, null, cancellationToken);
        return true;
    }

    private async Task<DraftDto> RequireAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        await drafts.FindAsync(scope, id, cancellationToken) ?? throw new ResourceNotFoundException("draft");

    [GeneratedRegex(@"/images/drafts/[0-9a-fA-F-]{36}/([0-9a-fA-F-]{36})$")]
    private static partial Regex PictureAddress();

    [GeneratedRegex(@"/api/v1/images/drafts/([0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})/([0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})")]
    private static partial Regex PictureOfDraft();

    [GeneratedRegex(@"cid:([0-9a-f]{32})(@|%40)cowlook")]
    private static partial Regex ContentReference();

    [GeneratedRegex(@"^[a-zA-Z0-9.+-]+/[a-zA-Z0-9.+-]+$")]
    private static partial Regex MediaType();

    /// <summary>The element around a quote. A draft is no quote.</summary>
    [GeneratedRegex(@"^\s*<div[^>]*cowlook-quote[^>]*>(.*)</div>\s*$", RegexOptions.Singleline)]
    private static partial Regex QuoteElement();
}
