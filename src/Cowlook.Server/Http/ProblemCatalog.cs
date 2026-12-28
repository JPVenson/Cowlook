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
            [ProblemCodes.UnsupportedMediaType] = (StatusCodes.Status415UnsupportedMediaType, false),
            [ProblemCodes.RateLimited] = (StatusCodes.Status429TooManyRequests, true),
            [ProblemCodes.AlreadyExists] = (StatusCodes.Status409Conflict, false),
            [ProblemCodes.ProviderUnreachable] = (StatusCodes.Status503ServiceUnavailable, true),
            [ProblemCodes.ProviderRefused] = (StatusCodes.Status422UnprocessableEntity, false),
            [ProblemCodes.InternalError] = (StatusCodes.Status500InternalServerError, false)
        }.ToFrozenDictionary(StringComparer.Ordinal);
}
