namespace Cowlook.Core.Providers;

/// <summary>What went wrong at a back end (architecture/04, 3.4). Section 12.1 there maps each kind to an action.</summary>
public enum ProviderErrorKind
{
    AuthenticationFailed,
    AuthenticationUnavailable,
    Unreachable,
    TlsFailure,
    ConnectionLost,
    Timeout,
    Transient,
    Throttled,
    LimitExceeded,
    QuotaExceeded,
    PermissionDenied,
    NotFound,
    AlreadyExists,
    NotSupported,
    Rejected,
    ProtocolViolation,
    Bug
}
