using Cowlook.Core.Contacts;
using Cowlook.Core.Repositories;

namespace Cowlook.Persistence.Entities;

/// <summary>cache.contact: one card of the server, its text unchanged, and what lists show of it.</summary>
internal sealed class ContactEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required Guid AddressBookId { get; init; }
    public required string RemoteKey { get; init; }

    /// <summary>Last part of the key. Distribution lists name their members by it.</summary>
    public required string RemoteName { get; init; }
    public string? RemoteVersion { get; set; }
    public required string Raw { get; set; }
    public string? Uid { get; set; }

    /// <summary>Null for a card that cannot be read.</summary>
    public ContactSummaryDto? Summary { get; set; }
    public ContactKind? Kind { get; set; }
    public bool HasPhoto { get; set; }

    /// <summary>A letter from a to z, or a sign behind them for everything else.</summary>
    public char Initial { get; set; }

    /// <summary>The name to sort by, folded.</summary>
    public required string SortKey { get; set; }
    public required string SearchText { get; set; }
    public long Change { get; set; }
    public AccountEntity? Account { get; init; }
    public AddressBookEntity? AddressBook { get; init; }
}
