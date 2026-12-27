namespace Cowlook.Core.Repositories;

public readonly record struct DevelopmentActionDto(int Changed, string? UndoToken);
