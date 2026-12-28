namespace Cowlook.Persistence.Entities;

/// <summary>cache.suggestion: somebody a message went to.</summary>
internal sealed class PersonEntity
{
    public required Guid PrincipalId { get; init; }

    /// <summary>In lower case.</summary>
    public required string Address { get; init; }
    public string? DisplayName { get; set; }
    public int UseCount { get; set; }
    public required DateTimeOffset LastUsedAt { get; set; }

    /// <summary>Somebody took it out of the suggestions. It stays out until it is used again.</summary>
    public bool IsHidden { get; set; }
}
