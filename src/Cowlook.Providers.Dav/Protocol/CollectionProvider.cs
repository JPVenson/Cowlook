using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Text;

namespace Cowlook.Providers.Dav.Protocol;

/// <summary>
/// Synchronises and changes the resources of a collection. Calendars and address books differ only in the names of the
/// requests and in the content.
/// </summary>
internal abstract class CollectionProvider(DavSession session, DavOptions options) : ICollectionProvider
{
    // SOGo's tag is the second of the last change. A tag this young may hide another change of the same second.
    private const int UncertainSeconds = 3;
    private const int MaxTokenSteps = 1_000;
    private const int MaxNameLength = 200;

    /// <summary>A directory with more entries is not copied (architecture/09, 5.8).</summary>
    private const int MaxDirectoryEntries = 5_000;

    protected DavSession Session => session;

    protected DavOptions Options => options;

    protected abstract PayloadFormat Format { get; }

    protected abstract string Extension { get; }

    protected abstract string ContentType { get; }

    /// <summary>The name of the REPORT that fetches several resources, and of the property with their text.</summary>
    protected abstract (XName Report, XName Data) Multiget { get; }

    public async IAsyncEnumerable<ObjectBatch> SyncAsync(
        ObjectSyncRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var collection = await CheckCollectionAsync(request.CollectionKey, cancellationToken);
        var checkpoint = DavCheckpoint.Read(request.Checkpoint);
        if (!request.CompareAll && request.ChangeMarker is not null && checkpoint is { Kind: DavCheckpointKind.Tag, IsUncertain: false }
            && checkpoint.Value == request.ChangeMarker)
        {
            yield return new([], [], request.Checkpoint);
            yield break;
        }

        var changes = await FindChangesByTokenAsync(collection, request, checkpoint, cancellationToken)
            ?? await FindChangesByVersionAsync(collection, request, checkpoint, cancellationToken);
        var removed = changes.Removed;
        foreach (var keys in changes.Changed.Chunk(options.MultigetBatchSize))
        {
            var fetched = await LoadAsync(collection, keys, cancellationToken);
            yield return new(fetched.Objects, [.. removed, .. fetched.MissingKeys], null);
            removed = [];
        }

        // The checkpoint comes last and alone, so that an interrupted pass is repeated and never skipped.
        yield return new([], removed, changes.Next.Write());
    }

    public async Task<ObjectFetchResult> FetchAsync(
        string collectionKey, IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
    {
        var collection = await CheckCollectionAsync(collectionKey, cancellationToken);
        if (keys.Any(key => DavPath.Normalize(key, session.BaseUrl) != key || DavPath.Parent(key) != collection))
        {
            throw new ProviderException(ProviderErrorKind.NotFound, "A resource does not belong to the collection.");
        }

        var objects = new List<RemoteObject>();
        var missing = new List<string>();
        foreach (var chunk in keys.Distinct(StringComparer.Ordinal).Chunk(options.MultigetBatchSize))
        {
            var fetched = await LoadAsync(collection, chunk, cancellationToken);
            objects.AddRange(fetched.Objects);
            missing.AddRange(fetched.MissingKeys);
        }

        return new(objects, missing);
    }

    public async Task<WriteResult> CreateAsync(NewObject item, CancellationToken cancellationToken)
    {
        var collection = await CheckCollectionAsync(item.CollectionKey, cancellationToken);
        if (item.Name.Length is 0 or > MaxNameLength || item.Name is "." or ".." || item.Format != Format)
        {
            throw new ProviderException(ProviderErrorKind.Rejected, "The name or the format of the new resource is not usable.");
        }

        CheckContent(item.Raw);
        var path = collection + DavPath.Encode(item.Name + ExtensionOf(item.Raw));
        if (!session.Profile.HonoursCreateCondition && await FindAsync(path, cancellationToken) is { } existing)
        {
            return new(WriteOutcome.AlreadyExists, existing);
        }

        var response = await TryWriteAsync(CreatePut(path, item.Raw, version: null), cancellationToken);
        if (response is null)
        {
            // The name is an id of this client, so an object with the same UID there is the one it tried to create.
            if (await FindAsync(path, cancellationToken) is { } stored)
            {
                return new(ReadUid(stored.Raw) == ReadUid(item.Raw) ? WriteOutcome.Applied : WriteOutcome.AlreadyExists, stored);
            }

            response = await session.SendAsync(CreatePut(path, item.Raw, version: null), cancellationToken);
        }

        switch (response.Status)
        {
            case HttpStatusCode.PreconditionFailed:
                return new(WriteOutcome.AlreadyExists, await FindAsync(path, cancellationToken));
            case HttpStatusCode.Conflict or HttpStatusCode.Forbidden when response.Violates("no-uid-conflict"):
            case HttpStatusCode.Conflict when session.Profile.HasBareConflicts:
                // SOGo answers the same status if somebody cannot be invited. Then there is no object with this UID.
                return await FindByUidAsync(collection, item.Raw, cancellationToken) is { } same
                    ? new(WriteOutcome.AlreadyExists, same)
                    : throw Refuse(response);
            default:
                return await ConfirmAsync(path, response, cancellationToken);
        }
    }

    public async Task<WriteResult> UpdateAsync(RemoteObject item, CancellationToken cancellationToken)
    {
        var path = await CheckObjectAsync(item.Key, cancellationToken);
        if (string.IsNullOrEmpty(item.Version) || item.Version == "*")
        {
            throw new ArgumentException("A resource is never replaced without knowing its version.", nameof(item));
        }

        CheckContent(item.Raw);
        if (!session.Profile.HonoursUpdateConditionOfDeleted && await FindVersionAsync(path, cancellationToken) != item.Version)
        {
            // A short time remains in which somebody can delete the resource. It would come back then.
            return await DescribeConflictAsync(path, cancellationToken);
        }

        var response = await TryWriteAsync(CreatePut(path, item.Raw, item.Version), cancellationToken);
        if (response is null)
        {
            var found = await FindAsync(path, cancellationToken);
            if (found is null || found.Version != item.Version)
            {
                return new(found is null ? WriteOutcome.Gone : WriteOutcome.Unconfirmed, found);
            }

            response = await session.SendAsync(CreatePut(path, item.Raw, item.Version), cancellationToken);
        }

        if (response.Status == HttpStatusCode.PreconditionFailed || response.IsMissing)
        {
            return await DescribeConflictAsync(path, cancellationToken);
        }

        if (!response.IsSuccess)
        {
            // SOGo refuses an attendee who writes on an older state than the organiser's with 403 instead of 412.
            var current = response.Status == HttpStatusCode.Forbidden ? await FindAsync(path, cancellationToken) : null;
            return current is not null && current.Version != item.Version ? new(WriteOutcome.Conflict, current) : throw Refuse(response);
        }

        return await ConfirmAsync(path, response, cancellationToken);
    }

    public async Task<WriteResult> MoveAsync(RemoteObject item, string targetCollectionKey, CancellationToken cancellationToken)
    {
        var path = await CheckObjectAsync(item.Key, cancellationToken);
        var target = await CheckCollectionAsync(targetCollectionKey, cancellationToken);
        ArgumentException.ThrowIfNullOrEmpty(item.Version);
        if (await FindVersionAsync(path, cancellationToken) != item.Version)
        {
            return await DescribeConflictAsync(path, cancellationToken);
        }

        var destination = target + path[(path.LastIndexOf('/') + 1)..];
        var response = await session.SendAsync(new("MOVE", path) { Destination = destination }, cancellationToken);
        if (response.IsMissing)
        {
            return new(WriteOutcome.Gone, null);
        }

        if (response.Status == HttpStatusCode.PreconditionFailed)
        {
            return new(WriteOutcome.AlreadyExists, await FindAsync(destination, cancellationToken));
        }

        if (!response.IsSuccess)
        {
            throw Refuse(response);
        }

        // SOGo ignores the name in the request and takes the UID.
        return new(WriteOutcome.Applied, await FindAsync(destination, cancellationToken) ?? await FindByUidAsync(target, item.Raw, cancellationToken)
            ?? throw new ProviderException(ProviderErrorKind.ProtocolViolation, "The moved resource cannot be found."));
    }

    public async Task<WriteResult> DeleteAsync(string key, string version, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(version);
        var path = await CheckObjectAsync(key, cancellationToken);
        if (!session.Profile.HonoursDeleteCondition && await FindVersionAsync(path, cancellationToken) != version)
        {
            return await DescribeConflictAsync(path, cancellationToken);
        }

        var request = new DavRequest("DELETE", path) { IfMatch = version };
        var response = await TryWriteAsync(request, cancellationToken);
        if (response is null)
        {
            var found = await FindVersionAsync(path, cancellationToken);
            if (found != version)
            {
                return found is null ? new(WriteOutcome.Applied, null) : await DescribeConflictAsync(path, cancellationToken);
            }

            response = await session.SendAsync(request, cancellationToken);
        }

        return response.Status == HttpStatusCode.PreconditionFailed ? await DescribeConflictAsync(path, cancellationToken)
            : response.IsMissing ? new(WriteOutcome.Gone, null)
            : response.IsSuccess ? new(WriteOutcome.Applied, null)
            : throw DavErrors.From(response);
    }

    protected abstract Task<IReadOnlyList<string>> GetHomesAsync(CancellationToken cancellationToken);

    /// <summary>Refuses text that the server would misunderstand or that would do harm there.</summary>
    /// <exception cref="ProviderException">Kind Rejected or LimitExceeded.</exception>
    protected abstract void CheckContent(string raw);

    protected virtual string ExtensionOf(string raw) => Extension;

    protected abstract string? ReadUid(string raw);

    protected abstract Task<RemoteObject?> FindByUidAsync(string collection, string raw, CancellationToken cancellationToken);

    protected async Task<string> CheckCollectionAsync(string key, CancellationToken cancellationToken) =>
        session.CheckCollection(key, await GetHomesAsync(cancellationToken));

    /// <summary>Reads the resources of a REPORT that contains their text.</summary>
    protected List<RemoteObject> ReadObjects(DavMultistatus answer) =>
        [.. answer.Resources.Where(resource => resource.Properties.ContainsKey(Multiget.Data))
            .Select(resource => new RemoteObject(resource.Path, resource.Text(DavNames.ETag), Format,
                RestoreLineEnds(resource.Properties[Multiget.Data].Value)))];

    protected static string? ReadTag(DavResource collection) => collection.Text(DavNames.CollectionTag) ?? collection.Text(DavNames.SyncToken);

    protected void CheckSize(string raw)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(raw) > options.MaxObjectBytes)
        {
            throw new ProviderException(ProviderErrorKind.LimitExceeded, "The resource is too large.");
        }
    }

    /// <summary>XML turns CRLF into LF. The formats demand CRLF, and a single GET delivers it.</summary>
    private static string RestoreLineEnds(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);

    private ProviderException Refuse(DavResponse response)
    {
        var failure = DavErrors.From(response);

        // SOGo: somebody blocks invitations, or a room is taken. The text names whom.
        return response.Status == HttpStatusCode.Conflict && session.Profile.HasBareConflicts && failure.Kind == ProviderErrorKind.Rejected
            ? new(ProviderErrorKind.PermissionDenied, failure.Diagnostic)
            : failure;
    }

    private async Task<string> CheckObjectAsync(string key, CancellationToken cancellationToken) =>
        session.CheckObject(key, await GetHomesAsync(cancellationToken));

    /// <summary>Uses the change tokens of RFC 6578.</summary>
    /// <returns>Null if the server has none or they are not reliable.</returns>
    private async Task<ChangeSet?> FindChangesByTokenAsync(
        string collection, ObjectSyncRequest request, DavCheckpoint? checkpoint, CancellationToken cancellationToken)
    {
        if (!session.Profile.TrustsSyncTokens || checkpoint is { Kind: not DavCheckpointKind.Token })
        {
            return null;
        }

        var token = request.CompareAll ? "" : checkpoint?.Value ?? "";
        var cached = await ReadCacheAsync(request.Cache, cancellationToken);
        var isComplete = token.Length == 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var changed = new HashSet<string>(StringComparer.Ordinal);
        var removed = new HashSet<string>(StringComparer.Ordinal);
        for (var step = 0; step < MaxTokenSteps; step++)
        {
            var response = await session.SendAsync(new("REPORT", collection)
            {
                Depth = 0,
                Xml = new(DavNames.Dav + "sync-collection", new XElement(DavNames.SyncToken, token),
                    new XElement(DavNames.Dav + "sync-level", "1"), new XElement(DavNames.Dav + "prop", new XElement(DavNames.ETag)))
            }, cancellationToken);
            if (response.IsMissing)
            {
                throw DavErrors.From(response);
            }

            if ((int)response.Status is >= 400 and < 500 or 501)
            {
                if (token.Length == 0)
                {
                    return null;
                }

                // The token has expired. An empty one lists everything.
                (token, isComplete) = ("", true);
                seen.Clear();
                changed.Clear();
                removed.Clear();
                continue;
            }

            var answer = session.ReadMultistatus(response);
            foreach (var resource in answer.Resources.Where(resource => IsMember(resource, collection)))
            {
                if (resource.Status == 404)
                {
                    removed.Add(resource.Path);
                    changed.Remove(resource.Path);
                    continue;
                }

                seen.Add(resource.Path);
                removed.Remove(resource.Path);
                if (resource.Text(DavNames.ETag) is not { } version || !cached.TryGetValue(resource.Path, out var known) || known != version)
                {
                    changed.Add(resource.Path);
                }
            }

            if (string.IsNullOrEmpty(answer.SyncToken))
            {
                return null;
            }

            if (!answer.IsTruncated)
            {
                removed.UnionWith(isComplete ? cached.Keys.Where(key => !seen.Contains(key)) : []);
                removed.IntersectWith(cached.Keys);
                return new([.. changed], [.. removed], new(DavCheckpointKind.Token, answer.SyncToken));
            }

            token = answer.SyncToken;
        }

        throw new ProviderException(ProviderErrorKind.ProtocolViolation, "The list of changes does not end.");
    }

    /// <summary>Compares the versions on the server with those in the cache (architecture/09, 5.3).</summary>
    private async Task<ChangeSet> FindChangesByVersionAsync(
        string collection, ObjectSyncRequest request, DavCheckpoint? checkpoint, CancellationToken cancellationToken)
    {
        var response = await session.SendAsync(new("PROPFIND", collection)
        {
            Depth = 1,
            Xml = new(DavNames.Dav + "propfind", new XElement(DavNames.Dav + "prop", new XElement(DavNames.ResourceType),
                new XElement(DavNames.ETag), new XElement(DavNames.LastModified), new XElement(DavNames.CollectionTag),
                new XElement(DavNames.SyncToken)))
        }, cancellationToken);
        var answer = session.ReadMultistatus(response);
        var self = answer.Resources.FirstOrDefault(resource => DavPath.AsCollection(resource.Path) == collection);
        if (self?.HasChild(DavNames.ResourceType, DavNames.Directory) == true && answer.Resources.Count > MaxDirectoryEntries)
        {
            throw new ProviderException(ProviderErrorKind.LimitExceeded, "The directory is too large to be copied.");
        }

        var cached = await ReadCacheAsync(request.Cache, cancellationToken);
        var present = new HashSet<string>(StringComparer.Ordinal);
        var changed = new List<string>();
        foreach (var resource in answer.Resources.Where(resource => IsMember(resource, collection)))
        {
            present.Add(resource.Path);
            var isKnown = resource.Text(DavNames.ETag) is { } version && cached.TryGetValue(resource.Path, out var known) && known == version;
            if (!isKnown || (session.Profile.RepeatsVersions && WasTouchedSince(resource, checkpoint?.Seconds)))
            {
                changed.Add(resource.Path);
            }
        }

        var tag = self is null ? null : ReadTag(self);
        var isUncertain = session.Profile.RepeatsVersions && DavCheckpoint.ReadSeconds(tag) is { } seconds
            && response.ServerTime is { } now && now.ToUnixTimeSeconds() - seconds < UncertainSeconds;
        return new(changed, [.. cached.Keys.Where(key => !present.Contains(key))],
            tag is null ? new(DavCheckpointKind.None, null) : new(DavCheckpointKind.Tag, tag, isUncertain));
    }

    /// <summary>
    /// Whether a resource changed at or after the last pass although its version is the same. Both times are of the same clock.
    /// </summary>
    private static bool WasTouchedSince(DavResource resource, long? seconds) => seconds is not null
        && DateTimeOffset.TryParse(resource.Text(DavNames.LastModified), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
        && time.ToUnixTimeSeconds() >= seconds;

    private static bool IsMember(DavResource resource, string collection) =>
        DavPath.Parent(resource.Path) == collection && !resource.Path.EndsWith('/')
        && !resource.HasChild(DavNames.ResourceType, DavNames.Dav + "collection");

    private static async Task<Dictionary<string, string?>> ReadCacheAsync(ICachedObjectView cache, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        await foreach (var item in cache.ReadAsync(cancellationToken))
        {
            result[item.Key] = item.Version;
        }

        return result;
    }

    private async Task<ObjectFetchResult> LoadAsync(string collection, string[] keys, CancellationToken cancellationToken)
    {
        if (keys.Length == 0)
        {
            return new([], []);
        }

        var response = await session.SendAsync(new("REPORT", collection)
        {
            Depth = 1,
            Xml = new(Multiget.Report, new XElement(DavNames.Dav + "prop", new XElement(DavNames.ETag), new XElement(Multiget.Data)),
                keys.Select(key => new XElement(DavNames.Href, key)))
        }, cancellationToken);
        if (response.IsMissing)
        {
            throw DavErrors.From(response);
        }

        // A server without this report gives the resources one by one.
        var isSupported = (int)response.Status is < 400 or >= 500 and not 501;
        var answer = isSupported ? session.ReadMultistatus(response) : null;
        var objects = answer is null ? [] : ReadObjects(answer).Where(item => keys.Contains(item.Key)).DistinctBy(item => item.Key).ToList();
        var missing = answer is null ? [] : answer.Resources.Where(resource => resource.Status is 404 or 410 && keys.Contains(resource.Path))
            .Select(resource => resource.Path).ToHashSet(StringComparer.Ordinal);

        // What the answer does not mention is not taken for deleted.
        foreach (var key in keys.Except(objects.Select(item => item.Key)).Where(key => !missing.Contains(key)).ToList())
        {
            if (await FindAsync(key, cancellationToken) is { } item)
            {
                objects.Add(item);
            }
            else
            {
                missing.Add(key);
            }
        }

        return new(objects, [.. missing]);
    }

    /// <returns>Null if nobody knows whether the write took effect.</returns>
    private async Task<DavResponse?> TryWriteAsync(DavRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await session.SendAsync(request, cancellationToken);
        }
        catch (ProviderException exception) when (exception.Kind is ProviderErrorKind.ConnectionLost or ProviderErrorKind.Timeout)
        {
            return null;
        }
    }

    private DavRequest CreatePut(string path, string raw, string? version) => new("PUT", path)
    {
        Text = raw,
        ContentType = ContentType,
        IfMatch = version,
        MustNotExist = version is null
    };

    /// <summary>
    /// Reads back what the server made of a write. The cache and the user see that and nothing else. A version in the answer
    /// does not mean that the text was stored as it was sent, whatever RFC 4791 says: neither SOGo nor Radicale does that.
    /// </summary>
    private async Task<WriteResult> ConfirmAsync(string path, DavResponse response, CancellationToken cancellationToken) =>
        response.IsSuccess ? new(WriteOutcome.Applied, await FindAsync(path, cancellationToken)) : throw Refuse(response);

    private async Task<WriteResult> DescribeConflictAsync(string path, CancellationToken cancellationToken) =>
        await FindAsync(path, cancellationToken) is { } current ? new(WriteOutcome.Conflict, current) : new(WriteOutcome.Gone, null);

    private async Task<RemoteObject?> FindAsync(string path, CancellationToken cancellationToken)
    {
        var response = await session.SendAsync(new("GET", path), cancellationToken);
        if (response.IsMissing)
        {
            return null;
        }

        return response.IsSuccess
            ? new(path, response.ETag ?? await FindVersionAsync(path, cancellationToken), Format, ContentText.Decode(response.Body))
            : throw DavErrors.From(response);
    }

    private async Task<string?> FindVersionAsync(string path, CancellationToken cancellationToken)
    {
        var response = await session.SendAsync(new("PROPFIND", path)
        {
            Depth = 0,
            Xml = new(DavNames.Dav + "propfind", new XElement(DavNames.Dav + "prop", new XElement(DavNames.ETag)))
        }, cancellationToken);
        return response.IsMissing ? null
            : session.ReadMultistatus(response).Resources.FirstOrDefault(resource => resource.Path == path)?.Text(DavNames.ETag);
    }

    private sealed record ChangeSet(IReadOnlyList<string> Changed, IReadOnlyList<string> Removed, DavCheckpoint Next);
}
