using Cowlook.Core.Rendering;

namespace Cowlook.Rendering.Html;

/// <summary>Numbers the remote content of a message. The same address has one number, however often it is used.</summary>
internal sealed class RemoteReferences(Func<RemoteReference, string?>? addressOf)
{
    private readonly Dictionary<(RemoteReferenceKind, string), int> _known = [];
    private readonly List<RemoteReference> _references = [];
    private readonly List<string> _hosts = [];
    private readonly HashSet<string> _knownHosts = new(StringComparer.Ordinal);
    private readonly Dictionary<int, string> _addresses = [];
    private int _dropped;

    public int Trackers { get; set; }

    /// <summary>The addresses of the host by reference number, where it gave one.</summary>
    public IReadOnlyDictionary<int, string> Addresses => _addresses;

    /// <summary>Returns the number of the reference, or null if the message has too many.</summary>
    public int? Register(RemoteReferenceKind kind, Uri target)
    {
        var address = UrlPolicy.Write(target);
        if (_known.TryGetValue((kind, address), out var index))
        {
            return index;
        }

        if (_references.Count == RenderPolicy.MaxRemoteReferences)
        {
            _dropped++;
            return null;
        }

        var reference = new RemoteReference(_references.Count + 1, kind, address);
        _references.Add(reference);
        _known.Add((kind, address), reference.Index);
        if (_knownHosts.Add(UrlPolicy.Host(target)))
        {
            _hosts.Add(UrlPolicy.Host(target));
        }

        if (HostAddress.AskAddress(addressOf, reference) is { } shown)
        {
            _addresses.Add(reference.Index, shown);
        }

        return reference.Index;
    }

    public RemoteContent ToContent() => _references.Count == 0 && Trackers == 0
        ? RemoteContent.None
        : new(_addresses.Count < _references.Count, _references, _hosts, Trackers, _dropped);
}
