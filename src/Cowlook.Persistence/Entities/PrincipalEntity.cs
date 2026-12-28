namespace Cowlook.Persistence.Entities;

/// <summary>core.principal: whoever a session authenticator identified (D-12).</summary>
internal sealed class PrincipalEntity
{
    public required Guid Id { get; init; }
    public required string BackEndId { get; init; }
    public required string Subject { get; init; }
    public string? DisplayName { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? LastSignInAt { get; set; }

    /// <summary>Another value for the same subject means another mailbox.</summary>
    public string? MailboxCreatedAt { get; init; }
}
