namespace Cowlook.Contracts;

/// <summary>Asks which messages of a folder a saved rule applies to. Nothing happens to them.</summary>
public sealed record RuleMatchRequest([NotEmptyId] Guid RuleId, [NotEmptyId] Guid FolderId);
