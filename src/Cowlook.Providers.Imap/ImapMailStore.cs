using System.Globalization;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Errors;
using Cowlook.Core.Mail;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using MimeKit;

namespace Cowlook.Providers.Imap;

/// <remarks>
/// A command that was cancelled halfway leaves MailKit without a usable connection, so tokens reach MailKit only while it
/// connects and while it waits. Every failure of the protocol closes the connection; the caller opens a new one.
/// </remarks>
internal sealed partial class ImapMailStore(ServerConnectors connectors, IProtocolTrace? trace) : Core.Mail.IMailStore
{
    private const MessageSummaryItems ListItems = MessageSummaryItems.UniqueId | MessageSummaryItems.Flags | MessageSummaryItems.InternalDate
        | MessageSummaryItems.Size | MessageSummaryItems.Envelope | MessageSummaryItems.BodyStructure | MessageSummaryItems.References;

    private static readonly string[] ListHeaders = ["Importance", "X-Priority", MessageMapper.DraftHeader, MessageMapper.LeaveHeader];

    /// <summary>Longer than the wait for news, which is a minute. While it works for long, for example on a search, Dovecot says so every few seconds.</summary>
    private static readonly TimeSpan Silence = TimeSpan.FromMinutes(2);

    /// <summary>How often a server is asked for news that does not tell them by itself.</summary>
    private static readonly TimeSpan QuestionInterval = TimeSpan.FromSeconds(20);

    /// <summary>RFC 4314, section 2.1.</summary>
    private static readonly (FolderRights Right, char Letter)[] RightLetters =
    [
        (FolderRights.See, 'l'), (FolderRights.Read, 'r'), (FolderRights.KeepSeen, 's'), (FolderRights.Flag, 'w'), (FolderRights.Insert, 'i'), (FolderRights.Post, 'p'),
        (FolderRights.CreateFolders, 'k'), (FolderRights.DeleteFolder, 'x'), (FolderRights.Delete, 't'), (FolderRights.Expunge, 'e'), (FolderRights.Administer, 'a')
    ];

    private readonly ImapClient _client = new(new ImapTrace()) { Timeout = 60_000 };
    private readonly Dictionary<string, FolderRights> _rights = new(StringComparer.Ordinal);
    private IMailFolder? _open;

    public bool IsConnected => _client is { IsConnected: true, IsAuthenticated: true };

    /// <summary>The server tells everything that has changed since a folder was open last. Without that, messages that are gone show only by their number.</summary>
    private bool TellsRemovals => _client.Capabilities.Contains(ImapCapability.QuickResync);

    private ImapTrace Trace => (ImapTrace)_client.ProtocolLogger;

    private bool HasChangeNumbers => TellsRemovals || _client.Capabilities.Contains(ImapCapability.CondStore);

    public async Task ConnectAsync(BackEndCredential credential, CancellationToken cancellationToken)
    {
        var connector = connectors.Get(credential.BackEndId);
        var endpoint = connector.Server.Imap.Endpoint;
        var stream = await connector.OpenAsync(endpoint, Silence, cancellationToken);
        Trace.Writer = trace?.Open(credential.UserName, "imap");
        try
        {
            await _client.ConnectAsync(stream, endpoint.Host, endpoint.Port, SecureSocketOptions.None, cancellationToken);
            if (credential.IsToken)
            {
                await _client.AuthenticateAsync(new SaslMechanismOAuth2(credential.UserName, credential.Password), cancellationToken);
            }
            else if (_client.AuthenticationMechanisms.Contains("PLAIN"))
            {
                await _client.AuthenticateAsync(new SaslMechanismPlain(credential.UserName, credential.Password), cancellationToken);
            }
            else
            {
                await _client.AuthenticateAsync(credential.UserName, credential.Password, cancellationToken);
            }

            Trace.IsSigningIn = false;
            if (TellsRemovals)
            {
                // Once, and before any folder is opened. Otherwise MailKit refuses it.
                await _client.EnableAsync(ImapFeatures.QuickResync, cancellationToken);
            }
        }
        catch (AuthenticationException exception) when (BusyAnswer().IsMatch(Trace.LastAnswer))
        {
            // It says nothing about the credential, so nobody has to enter another one.
            await CloseAsync();
            throw new BackEndUnavailableException($"{endpoint.Host}:{endpoint.Port} lets nobody in at the moment: {exception.Message}", exception);
        }
        catch (AuthenticationException exception)
        {
            await CloseAsync();
            throw new CredentialRefusedException("The mail server refused the credential.", exception);
        }
        catch (Exception exception) when (IsConnectionFailure(exception) && !cancellationToken.IsCancellationRequested)
        {
            await CloseAsync();
            throw new BackEndUnavailableException($"{endpoint.Host}:{endpoint.Port} broke off: {exception.Message}", exception);
        }
        catch
        {
            await CloseAsync();
            throw;
        }
    }

    public IReadOnlyList<string> ForeignRoots => [.. _client.SharedNamespaces.Concat(_client.OtherNamespaces).Where(space => space.Path.Length != 0).Select(space => space.Path + space.DirectorySeparator)];

    public Task<IReadOnlyList<RemoteFolder>> ListFoldersAsync(CancellationToken cancellationToken) => RunAsync("", async () =>
    {
        // A server may answer for the open folder from what this connection has seen of it (RFC 3501, section 6.3.10).
        await CloseFolderAsync();
        var items = StatusItems.Count | StatusItems.Unread | StatusItems.UidNext | StatusItems.UidValidity | (HasChangeNumbers ? StatusItems.HighestModSeq : StatusItems.None);
        var result = new List<RemoteFolder>();
        var foreign = _client.SharedNamespaces.Concat(_client.OtherNamespaces).ToArray();
        foreach (var space in _client.PersonalNamespaces.Concat(foreign))
        {
            foreach (var folder in await _client.GetFoldersAsync(space, items, subscribedOnly: false, CancellationToken.None))
            {
                // Dovecot lists the folders of others among the own ones as well, so only the name tells whose they are.
                var isShared = foreign.Any(other => other.Path.Length == 0 ? space == other
                    : folder.FullName == other.Path || folder.FullName.StartsWith(other.Path + other.DirectorySeparator, StringComparison.Ordinal));

                // The owner above their folders is no folder, but somebody has to know whose they are.
                if (folder.FullName.Length != 0 && (isShared || !folder.Attributes.HasFlag(FolderAttributes.NonExistent))
                    && foreign.All(other => other.Path != folder.FullName) && result.All(known => known.Path != folder.FullName))
                {
                    result.Add(ToFolder(folder, isShared) with { Rights = isShared ? await FindRightsAsync(folder) : null });
                }
            }
        }

        if (_client.Inbox is { } inbox && result.All(known => known.Path != inbox.FullName))
        {
            // Where every folder belongs below the inbox, the list has what is below it and not the inbox itself.
            await inbox.StatusAsync(items, CancellationToken.None);
            result.Insert(0, ToFolder(inbox, isShared: false));
        }

        return (IReadOnlyList<RemoteFolder>)result;
    });

    public Task<FolderStep> ReadChangesAsync(string path, FolderCursor? cursor, int limit, CancellationToken cancellationToken, bool isPassingOver = false) =>
        RunAsync(path, async () =>
        {
            var folder = await FindAsync(path);
            await CloseFolderAsync();
            var (removed, marks) = (new List<long>(), new List<RemoteMarks>());
            void OnVanished(object? sender, MessagesVanishedEventArgs vanished) => removed.AddRange(vanished.UniqueIds.Select(uid => (long)uid.Id));
            void OnMarked(object? sender, MessageFlagsChangedEventArgs changed)
            {
                if (changed.UniqueId is { } uid)
                {
                    marks.Add(new(uid.Id, MessageMapper.ToMarks(changed.Flags, changed.Keywords)));
                }
            }

            folder.MessagesVanished += OnVanished;
            folder.MessageFlagsChanged += OnMarked;
            try
            {
                await SelectAsync(folder, () => cursor is null || !TellsRemovals
                    ? folder.OpenAsync(FolderAccess.ReadWrite, CancellationToken.None)
                    : folder.OpenAsync(FolderAccess.ReadWrite, (uint)cursor.UidValidity, (ulong)cursor.HighestModSeq, [], CancellationToken.None));
            }
            finally
            {
                folder.MessagesVanished -= OnVanished;
                folder.MessageFlagsChanged -= OnMarked;
            }

            _open = folder;

            // Taken from the answer to the open, so that what arrives from now on is left for the next step.
            var (validity, next, change, total) = (folder.UidValidity, folder.UidNext?.Id ?? 1, (long)folder.HighestModSeq, folder.Count);
            var isReset = cursor is not null && cursor.UidValidity != validity;
            if (cursor is null || isReset)
            {
                return await ReadNewestAsync(folder, validity, next, change, total, limit, isReset, isPassingOver);
            }

            var tellsMarks = TellsRemovals || (change != 0 && cursor.HighestModSeq != 0);
            if (!TellsRemovals && tellsMarks && change != cursor.HighestModSeq && cursor.UidNext > 1)
            {
                var changed = await folder.FetchAsync(new UniqueIdRange(validity, (uint)cursor.CoveredFrom, (uint)cursor.UidNext - 1),
                    new FetchRequest(MessageSummaryItems.UniqueId | MessageSummaryItems.Flags) { ChangedSince = (ulong)cursor.HighestModSeq }, CancellationToken.None);
                marks.AddRange(changed.Where(item => item.Flags is not null).Select(item => new RemoteMarks(item.UniqueId.Id, MessageMapper.ToMarks(item.Flags!.Value, item.Keywords))));
            }

            var messages = new List<RemoteMessage>();
            var hasMore = false;
            var known = cursor.UidNext;
            if (next > known)
            {
                var fresh = await folder.SearchAsync(SearchQuery.Uids(new UniqueIdRange(validity, (uint)known, next - 1)), CancellationToken.None);
                var chunk = fresh.OrderBy(uid => uid.Id).Take(limit).ToArray();
                hasMore = fresh.Count > chunk.Length;
                if (chunk.Length != 0 && !isPassingOver)
                {
                    messages.AddRange(await FetchAsync(folder, chunk, withPreview: true));
                }

                known = hasMore ? chunk[^1].Id + 1 : next;
            }

            // With more to come, the old number of the last change stays: the marks are then read once more, which does no harm.
            return new(cursor with { UidNext = known, HighestModSeq = hasMore ? cursor.HighestModSeq : change },
                IsReset: false, messages, marks, removed, total, hasMore, TellsRemovals, tellsMarks);
        });

    public Task<FolderStep> ReadOlderAsync(string path, FolderCursor cursor, int limit, CancellationToken cancellationToken, bool isPassingOver = false) =>
        RunAsync(path, async () =>
        {
            var folder = await OpenAsync(path, cursor.UidValidity);
            var older = await folder.SearchAsync(
                SearchQuery.Uids(new UniqueIdRange(folder.UidValidity, 1, (uint)cursor.CoveredFrom - 1)), CancellationToken.None);
            var chunk = older.OrderByDescending(uid => uid.Id).Take(limit).ToArray();
            var messages = chunk.Length == 0 || isPassingOver ? [] : await FetchAsync(folder, chunk, withPreview: false);
            return new FolderStep(cursor with { CoveredFrom = older.Count > chunk.Length ? chunk[^1].Id : 1 },
                IsReset: false, messages, [], [], folder.Count);
        });

    public Task<IReadOnlyList<RemoteMarks>> ReadMarksAsync(string path, FolderCursor cursor, CancellationToken cancellationToken) =>
        RunAsync(path, async () =>
        {
            var folder = await OpenAsync(path, cursor.UidValidity);
            if (cursor.UidNext <= 1)
            {
                return [];
            }

            var range = new UniqueIdRange(folder.UidValidity, (uint)cursor.CoveredFrom, (uint)cursor.UidNext - 1);
            var found = await folder.FetchAsync(range, new FetchRequest(MessageSummaryItems.UniqueId | MessageSummaryItems.Flags), CancellationToken.None);
            return (IReadOnlyList<RemoteMarks>)[.. found.Where(item => item.Flags is not null)
                .Select(item => new RemoteMarks(item.UniqueId.Id, MessageMapper.ToMarks(item.Flags!.Value, item.Keywords)))];
        });

    public Task<IReadOnlyList<RemoteMessage>> ReadMessagesAsync(
        RemoteLocation location, bool withPreview, CancellationToken cancellationToken) => RunAsync(location.Path, async () =>
    {
        var folder = await OpenAsync(location.Path, location.UidValidity);
        return (IReadOnlyList<RemoteMessage>)await FetchAsync(folder, ToUids(location), withPreview);
    });

    public Task<IReadOnlyDictionary<long, string>> ReadPreviewsAsync(RemoteLocation location, CancellationToken cancellationToken) =>
        RunAsync(location.Path, async () =>
        {
            var folder = await OpenAsync(location.Path, location.UidValidity);
            var found = await folder.FetchAsync(ToUids(location), new FetchRequest(MessageSummaryItems.UniqueId | MessageSummaryItems.PreviewText), CancellationToken.None);
            return (IReadOnlyDictionary<long, string>)found.ToDictionary(item => (long)item.UniqueId.Id, item => MessageMapper.ToPreview(item.PreviewText) ?? "");
        });

    public Task ReadContentAsync(string path, long uidValidity, long uid, Stream target, CancellationToken cancellationToken) =>
        RunAsync(path, async () =>
        {
            var folder = await OpenAsync(path, uidValidity);
            await using var content = await folder.GetStreamAsync(new UniqueId((uint)uidValidity, (uint)uid), CancellationToken.None);
            await content.CopyToAsync(target, CancellationToken.None);
            return true;
        });

    public Task<(long? Used, long? Limit)> ReadQuotaAsync(CancellationToken cancellationToken) => RunAsync("INBOX", async () =>
    {
        if (!_client.Capabilities.Contains(ImapCapability.Quota))
        {
            return ((long?)null, (long?)null);
        }

        // Counted in units of 1024 bytes (RFC 2087).
        var quota = await _client.Inbox!.GetQuotaAsync(CancellationToken.None);
        return (quota.CurrentStorageSize * 1024L, quota.StorageLimit is { } limit and not 0 ? limit * 1024L : null);
    });

    public Task<IReadOnlyList<long>> SearchAsync(string path, string text, int limit, CancellationToken cancellationToken) =>
        RunAsync(path, async () =>
        {
            var folder = await OpenAsync(path, uidValidity: null);
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var query = words.Select(word => (SearchQuery)SearchQuery.MessageContains(word)).Aggregate((left, right) => left.And(right));
            return (IReadOnlyList<long>)[.. (await folder.SearchAsync(query, CancellationToken.None))
                .Select(uid => (long)uid.Id).OrderDescending().Take(limit)];
        });

    public Task<IReadOnlyList<long>> SearchPartAsync(string path, string? header, string text, CancellationToken cancellationToken) => RunAsync(path, async () =>
    {
        var folder = await OpenAsync(path, uidValidity: null);
        SearchQuery query = header is null ? SearchQuery.BodyContains(text) : SearchQuery.HeaderContains(header, text);
        return (IReadOnlyList<long>)[.. (await folder.SearchAsync(query, CancellationToken.None)).Select(uid => (long)uid.Id)];
    });

    public Task<IReadOnlyList<long>?> SearchStoredBeforeAsync(string path, long? uidValidity, DateTimeOffset before, CancellationToken cancellationToken) => RunAsync(path, async () =>
    {
        if (!_client.Capabilities.Contains(ImapCapability.SaveDate))
        {
            return null;
        }

        var folder = await OpenAsync(path, uidValidity);
        return (IReadOnlyList<long>?)[.. (await folder.SearchAsync(SearchQuery.SavedBefore(before.UtcDateTime), CancellationToken.None)).Select(uid => (long)uid.Id)];
    });

    public Task<long?> FindAsync(string path, string messageId, CancellationToken cancellationToken) => RunAsync(path, async () =>
    {
        var folder = await OpenAsync(path, uidValidity: null);
        var found = await folder.SearchAsync(SearchQuery.HeaderContains("Message-ID", messageId), CancellationToken.None);
        return found.Count == 0 ? (long?)null : found.Max(uid => uid.Id);
    });

    public Task<IReadOnlyList<long>> ListUidsAsync(string path, bool onlyUnread, CancellationToken cancellationToken) =>
        RunAsync(path, async () =>
        {
            var folder = await OpenAsync(path, uidValidity: null);
            return (IReadOnlyList<long>)[.. (await folder.SearchAsync(onlyUnread ? SearchQuery.NotSeen : SearchQuery.All, CancellationToken.None))
                .Select(uid => (long)uid.Id)];
        });

    public Task ChangeMarksAsync(RemoteLocation location, MarkChange change, CancellationToken cancellationToken) =>
        RunAsync(location.Path, async () =>
        {
            var folder = await OpenAsync(location.Path, location.UidValidity);
            foreach (var action in new[] { StoreAction.Add, StoreAction.Remove })
            {
                var isWanted = action == StoreAction.Add;
                var flags = (change.IsSeen == isWanted ? MessageFlags.Seen : MessageFlags.None)
                    | (change.IsFlagged == isWanted ? MessageFlags.Flagged : MessageFlags.None)
                    | (change.IsAnswered == isWanted ? MessageFlags.Answered : MessageFlags.None);
                string[] keywords =
                [
                    .. change.IsForwarded == isWanted ? new[] { MessageMapper.ForwardedKeyword } : [],
                    .. change.IsPinned == isWanted ? new[] { MessageMarks.PinKeyword } : [],
                    .. (isWanted ? change.Added : change.Removed) ?? []
                ];
                if (flags != MessageFlags.None || keywords.Length != 0)
                {
                    await folder.StoreAsync(ToUids(location), new StoreFlagsRequest(action, flags, keywords) { Silent = true }, CancellationToken.None);
                }
            }

            return true;
        });

    public Task<RelocationResult> MoveAsync(RemoteLocation location, string targetPath, CancellationToken cancellationToken) =>
        RunAsync(location.Path, async () =>
        {
            var folder = await OpenAsync(location.Path, location.UidValidity);
            var request = new RecordingMoveRequest(await FindAsync(targetPath));
            await folder.MoveToAsync(ToUids(location), request, CancellationToken.None);
            return request.Record.ToResult();
        });

    public Task<RelocationResult> CopyAsync(RemoteLocation location, string targetPath, CancellationToken cancellationToken) =>
        RunAsync(location.Path, async () =>
        {
            var folder = await OpenAsync(location.Path, location.UidValidity);
            var request = new RecordingCopyRequest(await FindAsync(targetPath));
            await folder.CopyToAsync(ToUids(location), request, CancellationToken.None);
            return request.Record.ToResult();
        });

    public Task DeleteAsync(RemoteLocation location, CancellationToken cancellationToken) => RunAsync(location.Path, async () =>
    {
        var folder = await OpenAsync(location.Path, location.UidValidity);
        var uids = ToUids(location);
        await folder.StoreAsync(uids, new StoreFlagsRequest(StoreAction.Add, MessageFlags.Deleted) { Silent = true }, CancellationToken.None);
        await folder.ExpungeAsync(uids, CancellationToken.None);
        return true;
    });

    public Task<AppendedMessage> AppendAsync(
        string path, Stream message, bool isDraft, DateTimeOffset receivedAt, CancellationToken cancellationToken, bool isRead = true) => RunAsync(path, async () =>
    {
        var folder = await FindAsync(path);
        using var parsed = await MimeMessage.LoadAsync(message, CancellationToken.None);
        var flags = (isRead ? MessageFlags.Seen : MessageFlags.None) | (isDraft ? MessageFlags.Draft : MessageFlags.None);
        if (await folder.AppendAsync(new AppendRequest(parsed, flags, receivedAt), CancellationToken.None) is { } uid)
        {
            return new AppendedMessage(uid.Validity, uid.Id);
        }

        // The server does not tell where it is. Without its place the copy of a draft would never be replaced and always be added.
        if (parsed.MessageId is not { Length: > 0 } messageId)
        {
            return new AppendedMessage(null, null);
        }

        folder = await OpenAsync(path, uidValidity: null);
        await _client.NoOpAsync(CancellationToken.None);
        var found = await folder.SearchAsync(SearchQuery.HeaderContains("Message-ID", messageId), CancellationToken.None);
        return found.Count == 0 ? new(null, null) : new(folder.UidValidity, found.Max(item => item.Id));
    });

    public Task<string> CreateFolderAsync(string? parentPath, string name, CancellationToken cancellationToken) => RunAsync(parentPath ?? "", async () =>
    {
        var parent = await FindParentAsync(parentPath);
        try
        {
            return (await parent.CreateAsync(name, isMessageFolder: true, CancellationToken.None))?.FullName ?? Combine(parent, name);
        }
        catch (ImapCommandException) when (parent.FullName.Length == 0 || _client.IsConnected)
        {
            // Repeating a request must not fail because the first one worked.
            if ((await parent.GetSubfoldersAsync(StatusItems.None, subscribedOnly: false, CancellationToken.None)).FirstOrDefault(folder => folder.Name == name) is { } existing)
            {
                return existing.FullName;
            }

            throw;
        }
    });

    public Task<string> MoveFolderAsync(string path, string? newParentPath, string newName, CancellationToken cancellationToken) =>
        RunAsync(path, async () =>
        {
            await CloseFolderAsync();
            var folder = await FindAsync(path);
            var parent = await FindParentAsync(newParentPath);
            await folder.RenameAsync(parent, newName, CancellationToken.None);
            return folder.FullName;
        });

    public Task DeleteFolderAsync(string path, CancellationToken cancellationToken) => RunAsync(path, async () =>
    {
        await CloseFolderAsync();
        await DeleteTreeAsync(await FindAsync(path));
        return true;
    });

    public Task<IReadOnlyList<FolderGrant>> ListGrantsAsync(string path, CancellationToken cancellationToken) => RunAsync(path, async () =>
    {
        var folder = await FindAsync(path);
        return (IReadOnlyList<FolderGrant>)[.. (await folder.GetAccessControlListAsync(CancellationToken.None)).Select(entry => new FolderGrant(entry.Name, ToRights(entry.Rights)))];
    });

    public Task SetGrantAsync(IReadOnlyList<string> paths, string person, FolderRights rights, CancellationToken cancellationToken) => RunAsync(paths.Count == 0 ? "" : paths[0], async () =>
    {
        foreach (var path in paths)
        {
            var folder = await FindAsync(path);
            if (rights == FolderRights.None)
            {
                await folder.RemoveAccessAsync(person, CancellationToken.None);
            }
            else
            {
                await folder.SetAccessRightsAsync(person, new(string.Concat(RightLetters.Where(right => rights.HasFlag(right.Right)).Select(right => right.Letter))), CancellationToken.None);
            }
        }

        return true;
    });

    public Task<bool> WaitForChangeAsync(TimeSpan limit, CancellationToken cancellationToken) => RunAsync("INBOX", async () =>
    {
        var folder = _client.Inbox ?? throw new BackEndRefusedException("The server has no inbox.");
        if (!folder.IsOpen)
        {
            // What came before this moment was not seen here, so the caller has to look.
            await folder.OpenAsync(FolderAccess.ReadOnly, CancellationToken.None);
            return true;
        }

        // It has been read-only since it was opened, so nothing here removes a message.
        if (!_client.Capabilities.Contains(ImapCapability.Idle))
        {
            return await AskForChangeAsync(folder, limit, cancellationToken);
        }

        // Ending the wait by its own token keeps the connection usable.
        using var done = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        done.CancelAfter(limit);
        var hasChanged = false;
        void OnChange(object? sender, EventArgs change)
        {
            hasChanged = true;
            done.Cancel();
        }

        folder.CountChanged += OnChange;
        folder.MessageFlagsChanged += OnChange;
        folder.MessagesVanished += OnChange;
        folder.MessageExpunged += OnChange;
        try
        {
            await _client.IdleAsync(done.Token, CancellationToken.None);
        }
        finally
        {
            folder.CountChanged -= OnChange;
            folder.MessageFlagsChanged -= OnChange;
            folder.MessagesVanished -= OnChange;
            folder.MessageExpunged -= OnChange;
        }

        return hasChanged;
    });

    public async ValueTask DisposeAsync()
    {
        await CloseAsync();
        _client.Dispose();
    }

    /// <summary>For a server that does not tell news by itself.</summary>
    private async Task<bool> AskForChangeAsync(IMailFolder folder, TimeSpan limit, CancellationToken cancellationToken)
    {
        var before = (folder.Count, folder.Unread);
        for (var waited = TimeSpan.Zero; waited < limit; waited += QuestionInterval)
        {
            await Task.Delay(QuestionInterval, cancellationToken);
            await _client.NoOpAsync(CancellationToken.None);
            if ((folder.Count, folder.Unread) != before)
            {
                return true;
            }
        }

        return false;
    }

    private static async Task DeleteTreeAsync(IMailFolder folder)
    {
        foreach (var child in await folder.GetSubfoldersAsync(StatusItems.None, subscribedOnly: false, CancellationToken.None))
        {
            await DeleteTreeAsync(child);
        }

        if (!folder.Attributes.HasFlag(FolderAttributes.NonExistent))
        {
            await folder.DeleteAsync(CancellationToken.None);
        }
    }

    private static async Task<FolderStep> ReadNewestAsync(
        IMailFolder folder, uint validity, uint next, long change, int total, int limit, bool isReset, bool isPassingOver)
    {
        if (isPassingOver && total != 0)
        {
            var passed = await folder.FetchAsync(Math.Max(0, total - limit), -1, new FetchRequest(MessageSummaryItems.UniqueId), CancellationToken.None);
            return new(new(validity, next, change, total <= limit || passed.Count == 0 ? 1 : passed.Min(summary => summary.UniqueId.Id)), isReset, [], [], [], total);
        }

        var messages = total == 0
            ? []
            : (await folder.FetchAsync(Math.Max(0, total - limit), -1, CreateRequest(withPreview: true), CancellationToken.None))
                .Where(summary => summary.UniqueId.Id < next).Select(MessageMapper.ToMessage).ToArray();
        var from = total <= limit || messages.Length == 0 ? 1 : messages.Min(message => message.Uid);
        return new(new(validity, next, change, from), isReset, messages, [], [], total);
    }

    private static FetchRequest CreateRequest(bool withPreview) =>
        new(withPreview ? ListItems | MessageSummaryItems.PreviewText : ListItems, ListHeaders);

    private static async Task<RemoteMessage[]> FetchAsync(IMailFolder folder, IList<UniqueId> uids, bool withPreview) =>
        [.. (await folder.FetchAsync(uids, CreateRequest(withPreview), CancellationToken.None)).Select(MessageMapper.ToMessage)];

    private static UniqueId[] ToUids(RemoteLocation location) =>
        [.. location.Uids.Select(uid => new UniqueId((uint)location.UidValidity, (uint)uid))];

    /// <summary>What the person may do in a folder of somebody else. It is asked once for each connection, which does not get old.</summary>
    private async Task<FolderRights?> FindRightsAsync(IMailFolder folder)
    {
        if (folder.Attributes.HasFlag(FolderAttributes.NoSelect) || folder.Attributes.HasFlag(FolderAttributes.NonExistent) || !_client.Capabilities.Contains(ImapCapability.Acl))
        {
            return null;
        }

        if (!_rights.TryGetValue(folder.FullName, out var rights))
        {
            try
            {
                rights = ToRights(await folder.GetMyAccessRightsAsync(CancellationToken.None));
            }
            catch (ImapCommandException)
            {
                // It has just been taken away. The next list does not have it any more.
                return null;
            }

            _rights.Add(folder.FullName, rights);
        }

        return rights;
    }

    private RemoteFolder ToFolder(IMailFolder folder, bool isShared)
    {
        var attributes = folder.Attributes;
        var role = folder.FullName.Equals("INBOX", StringComparison.OrdinalIgnoreCase) ? FolderRoles.Inbox
            : isShared ? null
            : attributes.HasFlag(FolderAttributes.Drafts) ? FolderRoles.Drafts
            : attributes.HasFlag(FolderAttributes.Sent) ? FolderRoles.Sent
            : attributes.HasFlag(FolderAttributes.Archive) ? FolderRoles.Archive
            : attributes.HasFlag(FolderAttributes.Junk) ? FolderRoles.Junk
            : attributes.HasFlag(FolderAttributes.Trash) ? FolderRoles.Trash : null;
        var isSelectable = !attributes.HasFlag(FolderAttributes.NoSelect) && !attributes.HasFlag(FolderAttributes.NonExistent);
        return new(folder.FullName, folder.Name, folder.ParentFolder is { FullName.Length: > 0 } parent ? parent.FullName : null, role,
            isSelectable, isShared, isSelectable ? folder.Count : 0, isSelectable ? folder.Unread : 0,

            // Without change numbers a message that was read elsewhere shows at least by the number of unread ones.
            HasChangeNumbers && folder.HighestModSeq != 0 ? string.Create(CultureInfo.InvariantCulture, $"{folder.UidValidity}.{folder.UidNext?.Id}.{folder.HighestModSeq}.{folder.Count}")
                : string.Create(CultureInfo.InvariantCulture, $"{folder.UidValidity}.{folder.UidNext?.Id}.u{folder.Unread}.{folder.Count}"),
            isSelectable && folder.UidValidity != 0 ? folder.UidValidity : null, folder.DirectorySeparator);
    }

    private static string Combine(IMailFolder parent, string name) =>
        parent.FullName.Length == 0 ? name : $"{parent.FullName}{parent.DirectorySeparator}{name}";

    /// <summary>Letters without a right of their own are left out, for example the old <c>c</c> and <c>d</c>.</summary>
    private static FolderRights ToRights(AccessRights rights) => RightLetters.Where(right => rights.Contains(new AccessRight(right.Letter)))
        .Aggregate(FolderRights.None, (all, right) => all | right.Right);

    private static bool IsConnectionFailure(Exception exception) => exception is IOException or SocketException or ProtocolException
        or ServiceNotConnectedException or ServiceNotAuthenticatedException or OperationCanceledException or TimeoutException;

    private async Task<IMailFolder> FindParentAsync(string? path) =>
        path is null ? _client.GetFolder(_client.PersonalNamespaces[0]) : await FindAsync(path);

    private async Task<IMailFolder> FindAsync(string path)
    {
        try
        {
            return await _client.GetFolderAsync(path, CancellationToken.None);
        }
        catch (FolderNotFoundException exception)
        {
            throw new FolderChangedException(path, exception);
        }
    }

    /// <summary>Opens the folder unless it is open, and makes sure that UIDs still mean what the caller thinks.</summary>
    private async Task<IMailFolder> OpenAsync(string path, long? uidValidity)
    {
        var folder = await FindAsync(path);
        if (!folder.IsOpen || folder.Access != FolderAccess.ReadWrite)
        {
            await SelectAsync(folder, () => folder.OpenAsync(FolderAccess.ReadWrite, CancellationToken.None));
        }

        _open = folder;
        return uidValidity is null || folder.UidValidity == uidValidity ? folder : throw new FolderChangedException(path);
    }

    /// <summary>MailKit remembers folders, so only opening one tells that it is gone.</summary>
    private static async Task SelectAsync(IMailFolder folder, Func<Task> open)
    {
        try
        {
            await open();
        }
        catch (ImapCommandException exception) when (exception.Response == ImapCommandResponse.No)
        {
            throw new FolderChangedException(folder.FullName, exception);
        }
    }

    private async Task CloseFolderAsync()
    {
        if (_open is { IsOpen: true })
        {
            await _open.CloseAsync(expunge: false, CancellationToken.None);
        }

        _open = null;
    }

    private async Task<T> RunAsync<T>(string path, Func<Task<T>> work)
    {
        if (!IsConnected)
        {
            throw new BackEndUnavailableException("The connection is closed.");
        }

        try
        {
            return await work();
        }
        catch (FolderNotFoundException exception)
        {
            throw new FolderChangedException(path, exception);
        }
        catch (MessageNotFoundException)
        {
            // Another program has deleted or moved it a moment ago.
            throw new ResourceNotFoundException("message");
        }
        catch (Exception exception) when (exception is ImapCommandException or CommandException)
        {
            throw new BackEndRefusedException(exception.Message, exception);
        }
        catch (Exception exception) when (IsConnectionFailure(exception))
        {
            await CloseAsync();
            throw new BackEndUnavailableException($"The connection broke off: {exception.Message}", exception);
        }
    }

    private async Task CloseAsync()
    {
        _open = null;
        try
        {
            if (_client.IsConnected)
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _client.DisconnectAsync(quit: _client.IsAuthenticated, limit.Token);
            }
        }
        catch (Exception exception) when (IsConnectionFailure(exception) || exception is CommandException)
        {
            // It is gone either way.
        }
    }

    /// <summary>
    /// A refusal that will pass (RFC 5530), and the sentence with which Exchange lets somebody in and yet not to the mailbox.
    /// </summary>
    [GeneratedRegex(@"^\S+ (?:NO|BAD) (?:\[(?:UNAVAILABLE|INUSE|LIMIT|SERVERBUG)\]|User is authenticated but not connected)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex BusyAnswer();
}
