namespace Cowlook.Persistence.Entities;

/// <summary>core.category.</summary>
internal sealed class CategoryEntity
{
    public required Guid AccountId { get; init; }

    /// <summary>In lower case.</summary>
    public required string Keyword { get; init; }
    public string? Name { get; init; }
    public required string Color { get; init; }
    public required int SortOrder { get; init; }
    public AccountEntity? Account { get; init; }
}
