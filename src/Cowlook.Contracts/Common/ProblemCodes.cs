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

    public const string InternalError = "internal-error";
}
