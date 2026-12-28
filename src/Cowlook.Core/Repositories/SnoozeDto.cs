using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>A message somebody wants to see again later.</summary>
/// <param name="InternetMessageId">Finds it at the mail server, wherever it has been moved.</param>
/// <param name="ReturnPath">The folder it came from.</param>
public sealed record SnoozeDto(Guid Id, AccountScope Account, string InternetMessageId, string ReturnPath, DateTimeOffset Until);
