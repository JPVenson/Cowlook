using Cowlook.Contracts;
using Cowlook.Core.Providers;

namespace Cowlook.Server.Services.Groupware;

internal static class CalendarSourceProblems
{
    /// <summary>The words of the API for a failure of a source. The person chose it and can do more about it than about the own server.</summary>
    public static string CodeOf(ProviderErrorKind kind) => kind switch
    {
        ProviderErrorKind.AuthenticationFailed or ProviderErrorKind.AuthenticationUnavailable or ProviderErrorKind.PermissionDenied => ProblemCodes.CredentialsRefused,
        ProviderErrorKind.NotFound or ProviderErrorKind.NotSupported or ProviderErrorKind.Rejected or ProviderErrorKind.ProtocolViolation => ProblemCodes.NoCalendar,
        ProviderErrorKind.LimitExceeded or ProviderErrorKind.QuotaExceeded => ProblemCodes.LimitExceeded,
        ProviderErrorKind.Bug => ProblemCodes.InternalError,
        _ => ProblemCodes.ProviderUnreachable
    };
}
