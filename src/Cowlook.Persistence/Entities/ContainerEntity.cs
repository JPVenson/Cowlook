namespace Cowlook.Persistence.Entities;

/// <summary>core.container: the durable id of a folder. It survives a purge of the cache (D-61).</summary>
internal sealed class ContainerEntity
{
    public const string MailFolder = "mailFolder";

    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required string Kind { get; init; }
    public required string RemoteKey { get; set; }
    public string? Role { get; set; }
    public int? SortOrder { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Since when the server no longer lists it.</summary>
    public DateTimeOffset? MissingSince { get; set; }
    public AccountEntity? Account { get; init; }
}
