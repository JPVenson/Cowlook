namespace Cowlook.Server.Management;

internal enum OperatorVerb
{
    Status,
    HealthCheck,
    BrokerHealthCheck,
    Version,
    List,
    Diagnose,
    Purge,
    EndSessions,
    ExportAudit,

    /// <summary>The only one besides <see cref="BrokerHealthCheck"/> that the broker answers.</summary>
    Sweep
}
