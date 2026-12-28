using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>What a rule can ask about a message without looking at its text.</summary>
public sealed record MessageFactsDto(
    MessageId Id, long Uid, string? From, IReadOnlyList<string> To, IReadOnlyList<string> Cc, string? Subject, long Size, bool HasAttachments);
