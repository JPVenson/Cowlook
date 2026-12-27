namespace Cowlook.Persistence.Entities;

/// <summary>core.user_settings: what the user chose explicitly.</summary>
internal sealed class UserSettingsEntity
{
    public required Guid PrincipalId { get; init; }
    public int SchemaVersion { get; set; } = 1;
    public Dictionary<string, string> Values { get; set; } = [];
    public long UpdatedChange { get; set; }
    public required DateTimeOffset UpdatedAt { get; set; }
}
