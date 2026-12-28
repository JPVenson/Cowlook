using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class AuditRepository(CowlookDbContext database) : IAuditRepository
{
    public void Add(AuditEventDto auditEvent) => database.AuditEvents.Add(new AuditEventEntity
    {
        At = auditEvent.At,
        Name = auditEvent.Name,
        Reason = auditEvent.Reason,
        PrincipalId = auditEvent.PrincipalId?.Value,
        AccountId = auditEvent.AccountId?.Value,
        SessionId = auditEvent.SessionId?.Value,
        ClientAddress = auditEvent.ClientAddress,
        UserAgent = auditEvent.UserAgent,
        TraceId = auditEvent.TraceId,
        Detail = auditEvent.Detail
    });

    public Task DeleteOlderThanAsync(DateTimeOffset limit, CancellationToken cancellationToken) =>
        database.AuditEvents.Where(row => row.At < limit).ExecuteDeleteAsync(cancellationToken);
}
