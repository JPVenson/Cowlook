namespace Cowlook.Persistence.Entities;

/// <summary>auth.session: one signed-in browser. An ended row stays until the audit retention removes it.</summary>
internal sealed class SessionEntity
{
    public required Guid Id { get; init; }
    public required Guid PrincipalId { get; init; }
    public required string Authenticator { get; init; }

    /// <summary>SHA-256 of the secret in the cookie. The secret itself is never stored.</summary>
    public required byte[] SecretHash { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset LastActivityAt { get; set; }
    public required DateTimeOffset AbsoluteExpiresAt { get; init; }
    public required bool IsSharedComputer { get; init; }
    public string? ClientAddress { get; init; }

    /// <summary>What earlier releases wrote. Nothing reads or writes it any more, and it goes with its row.</summary>
    public string? UserAgent { get; init; }

    /// <summary>A code of BrowserCodes. Null in rows that are older than the column.</summary>
    public string? Browser { get; init; }

    /// <summary>A code of SystemCodes. Null in rows that are older than the column.</summary>
    public string? System { get; init; }
    public DateTimeOffset? EndedAt { get; set; }
    public string? EndReason { get; set; }
}
