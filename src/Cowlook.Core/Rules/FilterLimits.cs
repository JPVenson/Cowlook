namespace Cowlook.Core.Rules;

/// <summary>Limits of rules and settings (architecture 08, 13.2). They are constants, not configuration.</summary>
public static class FilterLimits
{
    public const int MaxRules = 500;
    public const int MaxConditions = 50;
    public const int MaxExceptions = 50;
    public const int MaxActions = 20;
    public const int MaxValues = 100;
    public const int MaxValueLength = 1000;
    public const int MaxNameLength = 255;
    public const int MaxRecipients = 10;
    public const int MaxForwardingAddresses = 10;
    public const int MaxSubjectLength = 255;

    /// <summary>Of each text of an automatic reply, and of each as HTML.</summary>
    public const int MaxReplyBytes = 64 * 1024;
    public const int MaxReplyIntervalDays = 30;
    public const int MaxScriptBytes = 1024 * 1024;

    /// <summary>The largest number every filter implementation has to understand.</summary>
    public const long MaxSizeBytes = int.MaxValue - 1;
}
