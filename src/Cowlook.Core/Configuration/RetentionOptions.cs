namespace Cowlook.Core.Configuration;

public sealed record RetentionOptions(TimeSpan BodyIdleExpiry, TimeSpan AccountPurgeAfter, TimeSpan AuditLogAge);
