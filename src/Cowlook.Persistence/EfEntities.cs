namespace Cowlook.Persistence;

public sealed class PrincipalEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string? DisplayName { get; set; }
    public ICollection<AccountEntity> Accounts { get; set; } = [];
}

public sealed class AccountEntity
{
    public Guid Id { get; set; }
    public Guid PrincipalId { get; set; }
    public string BackendId { get; set; } = "";
    public string BackendType { get; set; } = "";
    public string Address { get; set; } = "";
    public string? DisplayName { get; set; }
    public PrincipalEntity? Principal { get; set; }
    public ICollection<FolderEntity> Folders { get; set; } = [];
}

public sealed class FolderEntity
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public string Name { get; set; } = "";
    public Guid? ParentId { get; set; }
    public string Role { get; set; } = "";
    public int Total { get; set; }
    public int Unread { get; set; }
    public bool IsSelectable { get; set; } = true;
    public AccountEntity? Account { get; set; }
}

public sealed class UserSettingsEntity
{
    public Guid PrincipalId { get; set; }
    public string Etag { get; set; } = "";
    public string ValuesJson { get; set; } = "{}";
}

public sealed class SessionEntity
{
    public Guid Id { get; set; }
    public Guid PrincipalId { get; set; }
    public string SecretHash { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastActivityAt { get; set; }
    public DateTimeOffset AbsoluteExpiresAt { get; set; }
    public TimeSpan IdleTimeout { get; set; }
    public bool SharedComputer { get; set; }
}
