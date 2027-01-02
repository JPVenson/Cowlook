namespace Cowlook.Core.Sogo;

/// <summary>Why something cannot be taken over.</summary>
public static class SogoObstacles
{
    /// <summary>A pattern or a regular expression.</summary>
    public const string Pattern = "pattern";

    /// <summary>"Any of these" together with a "not".</summary>
    public const string AnyNot = "any-not";

    /// <summary>A label that cannot be a category, or a mark cowlook's rules do not set.</summary>
    public const string Label = "label";

    /// <summary>Sends the message back with a text.</summary>
    public const string Reject = "reject";

    /// <summary>Sends somebody a notice.</summary>
    public const string Notify = "notify";

    /// <summary>The folder does not exist. <see cref="SogoRule.Detail"/> names it.</summary>
    public const string Folder = "folder";

    /// <summary>The folder belongs to somebody else, and no mail may be delivered there. <see cref="SogoRule.Detail"/> names it.</summary>
    public const string ForeignFolder = "foreign-folder";

    /// <summary>The operator does not let mail be sent there.</summary>
    public const string Target = "target";

    /// <summary>The mail server, or a limit.</summary>
    public const string Unsupported = "unsupported";

    /// <summary>Written by hand, or by a version of SOGo that is not known here.</summary>
    public const string Unknown = "unknown";

    /// <summary>cowlook's own one is switched on.</summary>
    public const string Own = "own";
}
