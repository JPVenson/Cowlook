namespace Cowlook.Contracts;

/// <summary>Who filters the mail of an account (architecture/08, section 2.2).</summary>
public static class RuleStates
{
    /// <summary>Nobody. The first change creates cowlook's filter.</summary>
    public const string Empty = "empty";

    /// <summary>Another program. Changes are refused until somebody has confirmed the take-over.</summary>
    public const string ForeignActive = "foreignActive";

    public const string Managed = "managed";

    /// <summary>cowlook has rules, but another filter or none is active.</summary>
    public const string ManagedInactive = "managedInactive";

    /// <summary>Another program has changed cowlook's filter. It can only be restored.</summary>
    public const string ModifiedExternally = "modifiedExternally";

    /// <summary>The mail server does not answer.</summary>
    public const string Unavailable = "unavailable";
}
