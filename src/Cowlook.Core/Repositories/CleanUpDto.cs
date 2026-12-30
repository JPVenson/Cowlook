using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>What is cleared away once a day.</summary>
/// <param name="Kind">One of <see cref="CleanUpKinds"/>.</param>
/// <param name="Sender">In lower case, or null for everybody.</param>
public sealed record CleanUpDto(Guid Id, AccountScope Account, FolderId FolderId, string Kind, string? Sender, int Days, DateTimeOffset CreatedAt, DateTimeOffset? LastRunAt = null, int Removed = 0);
