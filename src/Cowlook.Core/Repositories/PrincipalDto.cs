using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public sealed record PrincipalDto(
    PrincipalId Id, string BackEndId, string Subject, string? DisplayName, DateTimeOffset CreatedAt);
