namespace Cowlook.Contracts;

/// <summary>Every error of the API (RFC 9457). The client decides by <see cref="Code"/> and never shows the English texts alone.</summary>
/// <param name="Type"><c>urn:cowlook:problem:</c> followed by the code.</param>
/// <param name="Code">A constant of <see cref="ProblemCodes"/>.</param>
/// <param name="TraceId">Finds the request in the log of the server.</param>
/// <param name="Retryable">Whether the same request may succeed later without a change.</param>
/// <param name="RetryAfter">Seconds to wait, the same as the header <c>Retry-After</c>.</param>
/// <param name="Reason">
/// For <c>unauthenticated</c>: why there is no session, a constant of <see cref="SignInReasons"/>. For <c>conflict</c>: with what,
/// for example <c>two-replies</c>.
/// </param>
/// <param name="CurrentEtag">For <c>state-mismatch</c>: the version that is stored now.</param>
/// <param name="Errors">For <c>validation-failed</c> and every other code that is about single members: every finding.</param>
/// <param name="State">For <c>rules-foreign-script</c>: a constant of <see cref="RuleStates"/>.</param>
/// <param name="ItemId">For <c>rules-script-rejected</c>: the rule it is about.</param>
/// <param name="Line">For <c>rules-script-rejected</c>: line of the refused script.</param>
/// <param name="ProviderDiagnostic">What the mail server said. To be shown as plain text.</param>
/// <param name="Current">For <c>state-mismatch</c> of an event, a task or a contact: what is stored now.</param>
/// <param name="Count">For <c>exceptions-affected</c>: the number of occurrences.</param>
public sealed record Problem(
    string Type,
    string Title,
    int Status,
    string Code,
    string TraceId,
    bool Retryable = false,
    int? RetryAfter = null,
    string? Detail = null,
    string? Reason = null,
    string? CurrentEtag = null,
    IReadOnlyList<FieldError>? Errors = null,
    string? State = null,
    Guid? ItemId = null,
    int? Line = null,
    string? ProviderDiagnostic = null,
    CurrentState? Current = null,
    int? Count = null);
