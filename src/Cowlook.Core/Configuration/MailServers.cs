namespace Cowlook.Core.Configuration;

/// <summary>
/// The mail servers of this installation: the one people sign in to, and those the operator lets them add accounts of. Nobody can make
/// cowlook speak to another one.
/// </summary>
public sealed class MailServers(BackEndOptions own, IReadOnlyList<BackEndOptions> linkable)
{
    private readonly Dictionary<string, BackEndOptions> _all = linkable.Prepend(own).ToDictionary(server => server.Id, StringComparer.Ordinal);

    public BackEndOptions Own { get; } = own;

    /// <summary>In the order of the configuration.</summary>
    public IReadOnlyList<BackEndOptions> Linkable { get; } = linkable;

    public IReadOnlyCollection<string> Ids => _all.Keys;

    /// <summary>The server with this id, or null if the operator has taken it out of the configuration.</summary>
    public BackEndOptions? Find(string id) => _all.GetValueOrDefault(id);
}
