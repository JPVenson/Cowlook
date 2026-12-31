namespace Cowlook.Contracts;

/// <summary>Error codes of the unified API that this build can answer with.</summary>
public static class ProblemCodes
{
    public const string BadRequest = "bad-request";
    public const string ValidationFailed = "validation-failed";
    public const string Unauthenticated = "unauthenticated";
    public const string CsrfRejected = "csrf-rejected";
    public const string NotFound = "not-found";
    public const string PrincipalChanged = "principal-changed";
    public const string StateMismatch = "state-mismatch";
    public const string PayloadTooLarge = "payload-too-large";

    /// <summary>The text of a message or a signature is too long or too deeply nested to be cleaned.</summary>
    public const string TextRefused = "text-refused";
    public const string UnsupportedMediaType = "unsupported-media-type";
    public const string RateLimited = "rate-limited";
    public const string AlreadyExists = "already-exists";

    /// <summary>The mail server cannot be reached right now.</summary>
    public const string ProviderUnreachable = "provider-unreachable";

    /// <summary>The mail server understood the request and refused it.</summary>
    public const string ProviderRefused = "provider-refused";

    public const string DraftLocked = "draft-locked";
    public const string TooLate = "too-late";
    public const string NoRecipients = "no-recipients";
    public const string SenderNotGranted = "sender-not-granted";

    // Why a message could not be sent. They occur in the outbox, not as an answer.
    public const string SenderDenied = "sender-denied";
    public const string RecipientRefused = "recipient-refused";
    public const string TooManyRecipients = "too-many-recipients";
    public const string MessageTooLarge = "message-too-large";
    public const string MessageRefused = "message-refused";
    public const string AttachmentUnavailable = "attachment-unavailable";
    public const string AccessEnded = "access-ended";

    /// <summary>The header <c>If-Match</c> is missing.</summary>
    public const string PreconditionRequired = "precondition-required";

    /// <summary>The request contradicts something else that is set. <see cref="Problem.Reason"/> says what.</summary>
    public const string Conflict = "conflict";

    /// <summary>A right is missing at the server: a mailbox that may not filter, a read-only calendar, a meeting of somebody else.</summary>
    public const string PermissionDenied = "permission-denied";

    /// <summary>The account or the calendar cannot do this at all.</summary>
    public const string UnsupportedByAccount = "unsupported-by-account";
    public const string LimitExceeded = "limit-exceeded";

    /// <summary>The mailbox has no room left.</summary>
    public const string OverQuota = "over-quota";

    /// <summary>The disk of cowlook itself is nearly full, so it takes no files.</summary>
    public const string StorageLow = "storage-low";

    /// <summary>The operator does not allow this target.</summary>
    public const string PolicyViolation = "policy-violation";

    /// <summary>Another program filters the mail or has changed cowlook's filter. <see cref="Problem.State"/> says which.</summary>
    public const string RulesForeignScript = "rules-foreign-script";

    /// <summary>The mail server did not accept what cowlook wrote.</summary>
    public const string RulesScriptRejected = "rules-script-rejected";

    /// <summary>The change would orphan changed or deleted occurrences. The person has to decide.</summary>
    public const string ExceptionsAffected = "exceptions-affected";

    /// <summary>The rule of the series is too unusual for this change.</summary>
    public const string RecurrenceUnsupported = "recurrence-unsupported";

    /// <summary>Another server that the person has named does not accept the user name or the password.</summary>
    public const string CredentialsRefused = "credentials-refused";

    /// <summary>There is something at the address, but no calendar.</summary>
    public const string PassphraseWrong = "passphrase-wrong";
    public const string KeyUnusable = "key-unusable";
    public const string KeyMissing = "key-missing";
    public const string KeyLocked = "key-locked";
    public const string HiddenRecipients = "hidden-recipients";
    public const string NoCalendar = "no-calendar";

    /// <summary>There is no contact in the file.</summary>
    public const string NoContacts = "no-contacts";

    /// <summary>There is no message in the file.</summary>
    public const string NoMessages = "no-messages";

    public const string InternalError = "internal-error";
}
