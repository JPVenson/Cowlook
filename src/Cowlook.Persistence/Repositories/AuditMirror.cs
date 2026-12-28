using System.Security.Cryptography;
using Cowlook.Persistence.Entities;
using Microsoft.Extensions.Logging;

namespace Cowlook.Persistence.Repositories;

/// <summary>Repeats the audit log in the log of the process (architecture/12, section 7.6).</summary>
internal static partial class AuditMirror
{
    public const string Category = "Cowlook.Audit";

    /// <remarks>The detail stays in the table, because it can name people mail is sent on to.</remarks>
    public static void Write(ILogger logger, AuditEventEntity line) =>
        Log(logger, line.Name, line.Reason, line.PrincipalId, line.AccountId, Shorten(line.SessionId), line.ClientAddress);

    /// <summary>Enough to recognise a session, and no way back to its id.</summary>
    private static string? Shorten(Guid? session) => session is { } id ? Convert.ToHexStringLower(SHA256.HashData(id.ToByteArray()))[..8] : null;

    [LoggerMessage(540, LogLevel.Information, "{Name} {Reason} principal {Principal} account {Account} session {Session} from {ClientAddress}", EventName = "Audit")]
    private static partial void Log(ILogger logger, string name, string? reason, Guid? principal, Guid? account, string? session, string? clientAddress);
}
