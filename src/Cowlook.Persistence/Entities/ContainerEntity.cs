namespace Cowlook.Persistence.Entities;

/// <summary>core.container: the durable id of a folder, a calendar or an address book. It survives a purge of the cache (D-61).</summary>
internal sealed class ContainerEntity
{
    public const string MailFolder = "mailFolder";
    public const string Calendar = "calendar";
    public const string AddressBook = "addressBook";

    /// <summary>Role of the address book new contacts belong to.</summary>
    public const string Default = "default";

    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required string Kind { get; init; }
    public required string RemoteKey { get; set; }
    public string? Role { get; set; }

    /// <summary>Place in the list as it was read from the server.</summary>
    public int? SortOrder { get; set; }

    /// <summary>Place of a mail folder among those of the same parent, if the person has chosen one.</summary>
    public int? Position { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>Since when the server no longer lists it.</summary>
    public DateTimeOffset? MissingSince { get; set; }
    public AccountEntity? Account { get; init; }
}
