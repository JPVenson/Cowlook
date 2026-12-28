using Cowlook.Contracts;
using Cowlook.Core.Providers;

namespace Cowlook.Server.Services.Groupware;

internal static class ProviderProblems
{
    /// <summary>The words of the API for a failure of a calendar server (architecture/09, 4.7).</summary>
    public static string CodeOf(ProviderErrorKind kind) => kind switch
    {
        ProviderErrorKind.NotFound => ProblemCodes.NotFound,
        ProviderErrorKind.PermissionDenied => ProblemCodes.PermissionDenied,
        ProviderErrorKind.AlreadyExists => ProblemCodes.AlreadyExists,
        ProviderErrorKind.NotSupported => ProblemCodes.UnsupportedByAccount,
        ProviderErrorKind.LimitExceeded or ProviderErrorKind.QuotaExceeded or ProviderErrorKind.Rejected or ProviderErrorKind.ProtocolViolation =>
            ProblemCodes.ProviderRefused,
        ProviderErrorKind.Bug => ProblemCodes.InternalError,
        _ => ProblemCodes.ProviderUnreachable
    };
}
