namespace Cowlook.Providers.Sieve.Script;

/// <summary>Names for <c>require</c>.</summary>
internal static class SieveExtensions
{
    public const string FileInto = "fileinto";
    public const string Copy = "copy";
    public const string Flags = "imap4flags";
    public const string Variables = "variables";
    public const string Relational = "relational";
    public const string Numeric = "comparator-i;ascii-numeric";
    public const string Date = "date";
    public const string Envelope = "envelope";
    public const string Mime = "mime";
    public const string Body = "body";
    public const string Vacation = "vacation";
    public const string Include = "include";

    /// <summary>In the order in which a script names them.</summary>
    public static IReadOnlyList<string> All { get; } =
        [FileInto, Copy, Flags, Variables, Relational, Numeric, Date, Envelope, Mime, Body, Vacation, Include];
}
