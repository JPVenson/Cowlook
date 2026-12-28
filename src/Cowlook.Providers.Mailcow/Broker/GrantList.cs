using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>
/// The list of grants: one file on the broker's own volume, replaced as a whole at every change (D-119). It is not in
/// the database, because the server can write there.
/// </summary>
internal sealed class GrantList
{
    private readonly Lock _gate = new();
    private readonly string _path;
    private readonly Dictionary<string, Grant> _grants;

    public GrantList(string directory)
    {
        _path = Path.Combine(directory, "grants.json");
        _grants = File.Exists(_path)
            ? JsonSerializer.Deserialize(File.ReadAllBytes(_path), GrantListJson.Default.ListGrant)!.ToDictionary(grant => grant.Id, StringComparer.Ordinal)
            : new(StringComparer.Ordinal);
    }

    public IReadOnlyList<Grant> All
    {
        get
        {
            lock (_gate)
            {
                return [.. _grants.Values];
            }
        }
    }

    public Grant? Find(string id)
    {
        lock (_gate)
        {
            return _grants.GetValueOrDefault(id);
        }
    }

    /// <summary>On disk when it returns.</summary>
    public Grant Put(Grant grant)
    {
        lock (_gate)
        {
            _grants[grant.Id] = grant;
            Save();
            return grant;
        }
    }

    public void Remove(string id)
    {
        lock (_gate)
        {
            if (_grants.Remove(id))
            {
                Save();
            }
        }
    }

    private void Save()
    {
        var next = _path + ".new";
        using (var file = new FileStream(next, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, [.. _grants.Values], GrantListJson.Default.ListGrant);
            file.Flush(flushToDisk: true);
        }

        File.Move(next, _path, overwrite: true);
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(List<Grant>))]
internal sealed partial class GrantListJson : JsonSerializerContext;
