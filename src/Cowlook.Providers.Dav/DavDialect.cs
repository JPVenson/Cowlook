namespace Cowlook.Providers.Dav;

/// <summary>Which peculiarities of a server the client expects.</summary>
public enum DavDialect
{
    /// <summary>Follows the standards and finds out the rest.</summary>
    Generic,

    /// <summary>SOGo as mailcow ships it (architecture/09, 5).</summary>
    Sogo
}
