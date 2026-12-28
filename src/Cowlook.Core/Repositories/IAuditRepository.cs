namespace Cowlook.Core.Repositories;

/// <summary>The audit log. There is no way to change or remove a line, except by age.</summary>
public interface IAuditRepository
{
    void Add(AuditEventDto auditEvent);

    Task DeleteOlderThanAsync(DateTimeOffset limit, CancellationToken cancellationToken);
}
