namespace Cowlook.Core.Sogo;

/// <summary>A filter in the words of SOGo's settings.</summary>
/// <param name="Name">Null in a script, which has no names.</param>
/// <param name="IsAny">One test is enough. Without a test the filter is for every message.</param>
/// <param name="Text">The lines of a script nobody here understands, in place of tests and actions.</param>
public sealed record SogoFilter(string? Name, bool IsActive, bool IsAny, IReadOnlyList<SogoFilterTest> Tests, IReadOnlyList<SogoFilterAction> Actions, string? Text = null);
