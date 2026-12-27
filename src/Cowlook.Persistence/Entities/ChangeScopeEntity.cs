namespace Cowlook.Persistence.Entities;

/// <summary>core.change_scope: the change counter of a principal or of one account (D-20, D-58).</summary>
internal sealed class ChangeScopeEntity
{
    /// <summary>The account id, or the principal id where <see cref="AccountId"/> is null.</summary>
    public required Guid ScopeId { get; init; }
    public required Guid PrincipalId { get; init; }
    public Guid? AccountId { get; init; }

    /// <summary>Raised when the cache is purged, so that every token of the scope differs.</summary>
    public int Generation { get; set; } = 1;
    public long Counter { get; set; }

    /// <summary>State type to the counter value of its last change.</summary>
    public Dictionary<string, long> Changed { get; set; } = [];
}
