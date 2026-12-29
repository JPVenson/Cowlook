using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using Cowlook.Core.Providers;

namespace Cowlook.Providers.Graph;

/// <summary>
/// What calendars, task lists and address books of Microsoft Graph have in common. A key is the one of its collection followed by the one of the
/// entry, as with every other server. What cowlook compares are the versions of all entries, so there is no journal to remember.
/// </summary>
/// <param name="prefix">Of the keys, with a slash at both ends. It tells the kinds of collections apart.</param>
/// <param name="versionOf">Differs after every change of an entry.</param>
internal sealed class GraphCollection(GraphClient client, string prefix, Func<JsonObject, string?> versionOf)
{
    private const int BatchSize = 50;

    /// <summary>So many entries that are missing in a list are asked for one by one, because a list can shift while its pages are read.</summary>
    private const int MostChecked = 20;

    /// <summary>
    /// A name of our own at an entry, which nobody sees. It finds what a request has made whose answer was lost, where the service itself does
    /// not recognise a repeated one.
    /// </summary>
    private const string Mark = "String {6b0b8a3e-52b5-4b2c-9a53-7f3a1c0d9e41} Name cowlook";

    private static readonly SyncCheckpoint Compared = new("graph", 1, "");

    public static string IdOf(JsonObject item) => (string?)item["id"] ?? throw new ProviderException(ProviderErrorKind.ProtocolViolation, "Something has no id.");

    public bool Owns(string key) => key.StartsWith(prefix, StringComparison.Ordinal);

    public string KeyOf(string id) => $"{prefix}{id}/";

    /// <returns>The id of a collection, ready for an address.</returns>
    public string AddressOf(string collectionKey) => Owns(collectionKey) && collectionKey.EndsWith('/') && collectionKey.Length > prefix.Length + 1
        ? Uri.EscapeDataString(collectionKey[prefix.Length..^1]) : throw new ProviderException(ProviderErrorKind.NotFound, "The collection does not belong to this account.");

    public (string CollectionKey, string Id) Split(string key) => Owns(key) && key.LastIndexOf('/') is var end && end >= prefix.Length && end < key.Length - 1
        ? (key[..(end + 1)], key[(end + 1)..]) : throw new ProviderException(ProviderErrorKind.NotFound, "The entry does not belong to this account.");

    /// <param name="entries">Address of all entries, without a query.</param>
    /// <param name="everything">The query for all entries as a whole.</param>
    /// <param name="versions">The query for their versions, if the service gives them alone.</param>
    /// <param name="complete">Fetches an entry of which not everything is known. The second argument says whether it came with <paramref name="everything"/>.</param>
    /// <param name="read">Makes the text of an entry.</param>
    public async IAsyncEnumerable<ObjectBatch> SyncAsync(ObjectSyncRequest request, string entries, string everything, string versions, Func<JsonObject, bool, Task<JsonObject?>> complete,
        Func<string, JsonObject, RemoteObject> read, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var known = new Dictionary<string, string?>(StringComparer.Ordinal);
        await foreach (var version in request.Cache.ReadAsync(cancellationToken))
        {
            known[version.Key] = version.Version;
        }

        var (isFirst, listed, ready) = (known.Count == 0, new HashSet<string>(StringComparer.Ordinal), new List<RemoteObject>());
        await foreach (var item in client.ListAsync($"{entries}?{(isFirst ? everything : versions)}", cancellationToken))
        {
            var key = request.CollectionKey + IdOf(item);
            listed.Add(key);
            if (known.TryGetValue(key, out var version) && version == versionOf(item))
            {
                continue;
            }

            if (await complete(item, isFirst) is { } found && TryRead(found) is { } entry)
            {
                ready.Add(entry);
            }

            if (ready.Count == BatchSize)
            {
                yield return new([.. ready], [], null);
                ready.Clear();
            }
        }

        var missing = known.Keys.Where(key => !listed.Contains(key)).ToList();
        if (missing.Count <= MostChecked)
        {
            foreach (var key in missing.ToArray())
            {
                if (await FindAsync($"{entries}/{Uri.EscapeDataString(Split(key).Id)}", cancellationToken) is not null)
                {
                    missing.Remove(key);
                }
            }
        }

        yield return new([.. ready], missing, Compared);

        // Null for an entry nobody can make sense of. The others go on.
        RemoteObject? TryRead(JsonObject item)
        {
            try
            {
                return read(request.CollectionKey, item);
            }
            catch (ProviderException exception) when (exception.Kind == ProviderErrorKind.ProtocolViolation)
            {
                return null;
            }
        }
    }

    public async Task<ObjectFetchResult> FetchAsync(IReadOnlyCollection<string> keys, Func<string, Task<JsonObject?>> find, Func<string, JsonObject, RemoteObject> read)
    {
        var (found, missing) = (new List<RemoteObject>(), new List<string>());
        foreach (var key in keys)
        {
            var (collection, id) = Split(key);
            if (await find(id) is { } item)
            {
                found.Add(read(collection, item));
            }
            else
            {
                missing.Add(key);
            }
        }

        return new(found, missing);
    }

    /// <returns>Null if it is gone.</returns>
    public async Task<JsonObject?> FindAsync(string path, CancellationToken cancellationToken)
    {
        var (status, answer) = await client.SendAsync(HttpMethod.Get, path, null, cancellationToken);
        return status == HttpStatusCode.NotFound ? null : status == HttpStatusCode.OK && answer is not null ? answer : throw GraphClient.Explain(status, answer, null);
    }

    public async Task<JsonObject> WriteAsync(HttpMethod method, string path, JsonObject body, CancellationToken cancellationToken)
    {
        var (status, answer) = await client.SendAsync(method, path, body, cancellationToken);
        return status is HttpStatusCode.OK or HttpStatusCode.Created && answer is not null ? answer : throw GraphClient.Explain(status, answer, null);
    }

    public async Task DeleteAsync(string path, CancellationToken cancellationToken)
    {
        var (status, answer) = await client.SendAsync(HttpMethod.Delete, path, null, cancellationToken);
        if (status is not (HttpStatusCode.NoContent or HttpStatusCode.OK or HttpStatusCode.NotFound))
        {
            throw GraphClient.Explain(status, answer, null);
        }
    }

    /// <summary>Makes an entry once, however often it is asked for under the same name.</summary>
    /// <returns>The entry, and whether an earlier request has made it.</returns>
    public async Task<(JsonObject Item, bool IsKnown)> CreateOnceAsync(string entries, string name, JsonObject body, CancellationToken cancellationToken)
    {
        var filter = Uri.EscapeDataString($"singleValueExtendedProperties/Any(ep: ep/id eq '{Mark}' and ep/value eq '{name.Replace("'", "''", StringComparison.Ordinal)}')");
        await foreach (var item in client.ListAsync($"{entries}?$filter={filter}", cancellationToken))
        {
            return (item, true);
        }

        body["singleValueExtendedProperties"] = new JsonArray(new JsonObject { ["id"] = Mark, ["value"] = name });
        return (await WriteAsync(HttpMethod.Post, entries, body, cancellationToken), false);
    }
}
