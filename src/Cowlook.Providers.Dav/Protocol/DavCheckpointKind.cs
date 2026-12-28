namespace Cowlook.Providers.Dav.Protocol;

internal enum DavCheckpointKind
{
    /// <summary>The server has no marker, so every pass compares all versions.</summary>
    None,

    /// <summary>The collection tag, a common extension.</summary>
    Tag,

    /// <summary>The change token of RFC 6578.</summary>
    Token
}
