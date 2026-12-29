namespace Cowlook.Persistence.Entities;

/// <summary>core.account_credential: the password of an account a person has added.</summary>
internal sealed class AccountCredentialEntity
{
    public required Guid AccountId { get; init; }
    public AccountEntity? Account { get; init; }
    public required string GrantId { get; init; }
    public required byte[] ProtectedSecret { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? RefusedAt { get; set; }
}
