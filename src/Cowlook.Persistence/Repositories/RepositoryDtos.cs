using Cowlook.Core;

namespace Cowlook.Persistence.Repositories;

/// Read-only persistence DTOs. Entity types never cross the repository boundary.
public sealed record PrincipalDto(Guid Id, string Name, string? DisplayName);
public sealed record AccountDto(Guid Id, Guid PrincipalId, string BackendId, string BackendType, string Address, string? DisplayName);
public sealed record FolderDto(Guid Id, Guid AccountId, string Name, Guid? ParentId, string Role, int Total, int Unread, bool IsSelectable = true);
public sealed record SettingsDto(string Etag, IReadOnlyDictionary<string, string> ExplicitValues)
{
    public bool Equals(SettingsDto? other)
    {
        if (other is null || !string.Equals(Etag, other.Etag, StringComparison.Ordinal)
            || ExplicitValues.Count != other.ExplicitValues.Count)
            return false;
        return ExplicitValues.All(pair => other.ExplicitValues.TryGetValue(pair.Key, out var value)
            && string.Equals(pair.Value, value, StringComparison.Ordinal));
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Etag, StringComparer.Ordinal);
        foreach (var pair in ExplicitValues.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            hash.Add(pair.Key, StringComparer.Ordinal);
            hash.Add(pair.Value, StringComparer.Ordinal);
        }
        return hash.ToHashCode();
    }
}
public sealed record SessionDto(Guid Id, Guid PrincipalId, DateTimeOffset CreatedAt, DateTimeOffset AbsoluteExpiresAt,
    DateTimeOffset LastActivityAt, TimeSpan IdleTimeout, bool SharedComputer)
{
    public bool IsExpired(DateTimeOffset now) => now >= AbsoluteExpiresAt || now - LastActivityAt >= IdleTimeout;
}

public sealed record SessionCreationDto(SessionDto Row, string Secret);
