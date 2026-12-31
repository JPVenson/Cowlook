using System.Collections.Frozen;
using Cowlook.Contracts;

namespace Cowlook.Server.Http;

/// <summary>The status of every problem code, and whether repeating the request can help (architecture/05, section 3.10).</summary>
internal static class ProblemCatalog
{
    public static readonly FrozenDictionary<string, (int Status, bool IsRetryable)> Entries =
        new Dictionary<string, (int, bool)>
        {
            [ProblemCodes.BadRequest] = (StatusCodes.Status400BadRequest, false),
            [ProblemCodes.ValidationFailed] = (StatusCodes.Status400BadRequest, false),
            [ProblemCodes.Unauthenticated] = (StatusCodes.Status401Unauthorized, false),
            [ProblemCodes.CsrfRejected] = (StatusCodes.Status403Forbidden, false),
            [ProblemCodes.NotFound] = (StatusCodes.Status404NotFound, false),
            [ProblemCodes.PrincipalChanged] = (StatusCodes.Status409Conflict, false),
            [ProblemCodes.StateMismatch] = (StatusCodes.Status412PreconditionFailed, false),
            [ProblemCodes.PayloadTooLarge] = (StatusCodes.Status413PayloadTooLarge, false),
            [ProblemCodes.TextRefused] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.UnsupportedMediaType] = (StatusCodes.Status415UnsupportedMediaType, false),
            [ProblemCodes.RateLimited] = (StatusCodes.Status429TooManyRequests, true),
            [ProblemCodes.AlreadyExists] = (StatusCodes.Status409Conflict, false),
            [ProblemCodes.ProviderUnreachable] = (StatusCodes.Status503ServiceUnavailable, true),
            [ProblemCodes.ProviderRefused] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.DraftLocked] = (StatusCodes.Status409Conflict, false),
            [ProblemCodes.TooLate] = (StatusCodes.Status409Conflict, false),
            [ProblemCodes.RecipientRefused] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.TooManyRecipients] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.NoRecipients] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.SenderNotGranted] = (StatusCodes.Status422UnprocessableEntity, false),

            // These end a message in the outbox and are never the answer to a request, except where a later check comes first.
            [ProblemCodes.SenderDenied] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.MessageTooLarge] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.MessageRefused] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.AttachmentUnavailable] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.AccessEnded] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.PreconditionRequired] = (StatusCodes.Status428PreconditionRequired, false),
            [ProblemCodes.Conflict] = (StatusCodes.Status409Conflict, false),
            [ProblemCodes.PermissionDenied] = (StatusCodes.Status403Forbidden, false),
            [ProblemCodes.UnsupportedByAccount] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.LimitExceeded] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.OverQuota] = (StatusCodes.Status507InsufficientStorage, false),
            [ProblemCodes.StorageLow] = (StatusCodes.Status507InsufficientStorage, true),
            [ProblemCodes.PolicyViolation] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.RulesForeignScript] = (StatusCodes.Status409Conflict, false),
            [ProblemCodes.RulesScriptRejected] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.ExceptionsAffected] = (StatusCodes.Status409Conflict, false),
            [ProblemCodes.RecurrenceUnsupported] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.CredentialsRefused] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.PassphraseWrong] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.KeyUnusable] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.KeyMissing] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.KeyLocked] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.HiddenRecipients] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.NoCalendar] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.NoContacts] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.NoMessages] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.InternalError] = (StatusCodes.Status500InternalServerError, false)
        }.ToFrozenDictionary(StringComparer.Ordinal);
}
