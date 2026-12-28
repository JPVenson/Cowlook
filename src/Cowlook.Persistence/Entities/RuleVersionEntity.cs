namespace Cowlook.Persistence.Entities;

/// <summary>core.rule_version: the last filter cowlook has written for an account, and the one before.</summary>
internal sealed class RuleVersionEntity
{
    public required Guid AccountId { get; init; }

    public AccountEntity? Account { get; init; }

    public string? WrittenRevision { get; set; }

    public byte[]? Written { get; set; }

    public byte[]? Previous { get; set; }

    /// <summary>False if another program had changed it. It is kept as text and cannot be restored.</summary>
    public bool IsPreviousGenuine { get; set; }

    public string[] RedirectTargets { get; set; } = [];

    public required DateTimeOffset UpdatedAt { get; set; }
}
