using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>One line of the audit log. It never holds a password, a token or the content of a message.</summary>
/// <param name="Name">What happened, for example <c>session.signed-in</c>.</param>
/// <param name="Reason">Why, or null if it went well.</param>
/// <param name="Detail">What exactly, for example the addresses mail is sent on to.</param>
public sealed record AuditEventDto(
    DateTimeOffset At,
    string Name,
    string? Reason = null,
    PrincipalId? PrincipalId = null,
    AccountId? AccountId = null,
    SessionId? SessionId = null,
    string? ClientAddress = null,
    string? UserAgent = null,
    string? TraceId = null,
    string? Detail = null);
