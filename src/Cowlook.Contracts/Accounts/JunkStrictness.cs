namespace Cowlook.Contracts;

/// <summary>How soon the spam filter takes a message for junk.</summary>
public static class JunkStrictness
{
    /// <summary>As the administrator has set it for everybody.</summary>
    public const string Usual = "usual";
    public const string Strict = "strict";
    public const string Lenient = "lenient";

    /// <summary>Numbers somebody has chosen in the pages of the mail server.</summary>
    public const string Own = "own";
}
