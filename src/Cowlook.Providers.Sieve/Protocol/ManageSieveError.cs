namespace Cowlook.Providers.Sieve.Protocol;

internal enum ManageSieveError
{
    /// <summary>Connection refused or lost, time-out, <c>BYE</c> or <c>TRYLATER</c>.</summary>
    Unavailable,

    /// <summary>No STARTTLS, or a certificate that is not trusted. No credential was sent.</summary>
    Insecure,

    /// <summary>The server said something RFC 5804 does not allow, or more than the limits.</summary>
    Protocol,

    AuthenticationFailed,
    Quota,
    NonExistent,
    AlreadyExists,

    /// <summary>The active script cannot be deleted.</summary>
    Active,

    /// <summary>Any other <c>NO</c>.</summary>
    Refused
}
