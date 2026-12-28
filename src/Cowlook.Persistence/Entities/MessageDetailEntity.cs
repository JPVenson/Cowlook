namespace Cowlook.Persistence.Entities;

/// <summary>cache.message_detail: what is needed only when a message is opened or searched for.</summary>
internal sealed class MessageDetailEntity
{
    public required Guid AccountId { get; init; }
    public required Guid MessageId { get; init; }
    public string? InternetMessageId { get; init; }
    public string[] References { get; init; } = [];
    public AddressColumn[] To { get; init; } = [];
    public AddressColumn[] Cc { get; init; } = [];
    public AddressColumn[] Bcc { get; init; } = [];
    public AddressColumn[] ReplyTo { get; init; } = [];
    public string? SenderName { get; init; }
    public string? SenderAddress { get; init; }
    public string? DraftKey { get; init; }

    /// <summary>Subject, addresses and preview, folded.</summary>
    public required string SearchText { get; set; }
    public AccountEntity? Account { get; init; }
}
