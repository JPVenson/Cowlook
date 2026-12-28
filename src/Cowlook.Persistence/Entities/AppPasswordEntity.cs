namespace Cowlook.Persistence.Entities;

/// <summary>auth.app_password: what cowlook signs in with at the mail server.</summary>
internal sealed class AppPasswordEntity
{
    public required string GrantId { get; init; }
    public required Guid AccountId { get; init; }
    public AccountEntity? Account { get; init; }
    public required byte[] ProtectedSecret { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public bool IsWithdrawn { get; set; }
}
