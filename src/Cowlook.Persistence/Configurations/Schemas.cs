namespace Cowlook.Persistence.Configurations;

/// <summary>The schema of a table is its backup class: only <see cref="Core"/> is in the dump.</summary>
internal static class Schemas
{
    /// <summary>Durable data.</summary>
    public const string Core = "core";

    /// <summary>Rebuildable by signing in again.</summary>
    public const string Auth = "auth";

    /// <summary>Rebuildable by synchronising again.</summary>
    public const string Cache = "cache";

    /// <summary>Who signed in and what was done. Kept for as long as the operator says.</summary>
    public const string Audit = "audit";

    /// <summary>Collation of keys and other opaque strings: compared by byte.</summary>
    public const string ByteOrder = "C";
}
