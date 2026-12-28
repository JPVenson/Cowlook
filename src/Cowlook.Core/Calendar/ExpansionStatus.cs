namespace Cowlook.Core.Calendar;

public enum ExpansionStatus
{
    Complete,

    /// <summary>A limit was reached. The occurrences up to it are there.</summary>
    Truncated,

    /// <summary>The rule cannot be read or has parts that are not supported. Only the start and extra dates are there.</summary>
    RuleUnsupported
}
