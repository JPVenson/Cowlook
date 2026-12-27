namespace Cowlook.Contracts;

public sealed record DemoMessageActionResult(int Changed, string? UndoToken = null);
