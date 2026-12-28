namespace Cowlook.Core.Rules;

public static class FilterIssueCodes
{
    public const string Required = "required";
    public const string TooLong = "too-long";
    public const string TooMany = "too-many";
    public const string OutOfRange = "out-of-range";
    public const string InvalidValue = "invalid-value";
    public const string InvalidCharacter = "invalid-character";
    public const string InvalidAddress = "invalid-address";
    public const string InvalidHeaderName = "invalid-header-name";
    public const string DuplicateId = "duplicate-id";

    /// <summary>"All messages" stands beside another condition or among the exceptions.</summary>
    public const string ExclusiveCondition = "exclusive-condition";

    /// <summary>More than one of moving, deleting and marking as junk.</summary>
    public const string SeveralFinalActions = "several-final-actions";

    public const string FolderNotFound = "folder-not-found";

    /// <summary>Mail would be sent to the mailbox it comes from.</summary>
    public const string OwnAddress = "own-address";

    /// <summary>The period of an automatic reply is over before it is switched on.</summary>
    public const string PeriodEnded = "period-ended";

    public const string Unsupported = "unsupported";
    public const string PolicyViolation = "policy-violation";
}
