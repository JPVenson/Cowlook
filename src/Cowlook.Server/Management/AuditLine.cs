namespace Cowlook.Server.Management;

/// <summary>A record of the audit log as <c>audit export</c> writes it.</summary>
internal sealed record AuditLine(
    DateTimeOffset At, string Name, string? Reason, Guid? PrincipalId, Guid? AccountId, Guid? SessionId, string? ClientAddress, string? UserAgent, string? Detail);
