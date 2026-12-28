namespace Cowlook.Core.Rules;

/// <summary>Why the filter of a mailbox was not read or changed. In every case the active script is the one from before.</summary>
public enum FilterError
{
    /// <summary>Not reachable, too slow, or the connection was lost. Can be repeated.</summary>
    BackendUnavailable,

    /// <summary>The credential was refused, or the mailbox may not use filters.</summary>
    AuthenticationDenied,

    /// <summary>The script changed since the revision the caller named. <see cref="FilterException.Current"/> has the fresh state.</summary>
    Conflict,

    /// <summary>Another program's script is active, or none although cowlook has one. A take-over is needed.</summary>
    ForeignActiveScript,

    /// <summary>Another program changed cowlook's script. It has to be restored first.</summary>
    ModifiedExternally,

    /// <summary>Automatic replies would be on in cowlook and in the previous script.</summary>
    TwoReplies,

    ValidationFailed,

    /// <summary>The account or the mail server lacks something the change needs.</summary>
    Unsupported,

    /// <summary>A redirect to a domain the operator does not allow.</summary>
    PolicyViolation,

    LimitExceeded,

    QuotaExceeded,

    /// <summary>The mail server refused the generated script. <see cref="FilterException.ServerText"/> says why.</summary>
    ScriptRejected,

    /// <summary>There is no script to go back to, or no version to restore.</summary>
    NotFound,

    /// <summary>Any other refusal by the mail server.</summary>
    ProviderError
}
