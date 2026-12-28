namespace Cowlook.Core.Rules;

/// <summary>Codes of <see cref="FilterSnapshot.Warnings"/> and <see cref="RuleWarning"/>.</summary>
public static class FilterWarnings
{
    /// <summary>Folders, own addresses or the primary identity changed since the script was written.</summary>
    public const string RegenerationPending = "regeneration-pending";

    /// <summary>cowlook and the previous script both answer. The mail server then sends nothing and sorts nothing.</summary>
    public const string TwoReplies = "two-replies";

    /// <summary>cowlook's inactive script cannot be read. Activating it starts from the stored copy or from nothing.</summary>
    public const string UnreadableScript = "unreadable-script";

    public const string MissingFolder = "missing-folder";
    public const string PolicyViolation = "policy-violation";
    public const string UnsupportedOnServer = "unsupported-on-server";
}
