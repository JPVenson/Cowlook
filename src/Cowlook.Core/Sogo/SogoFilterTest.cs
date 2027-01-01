namespace Cowlook.Core.Sogo;

/// <param name="Field"><c>from</c>, <c>to</c>, <c>cc</c>, <c>to_or_cc</c>, <c>subject</c>, <c>header</c>, <c>body</c> or <c>size</c>.</param>
/// <param name="Operator"><c>is</c>, <c>contains</c>, <c>matches</c>, <c>regex</c>, <c>over</c> or <c>under</c>, each also with <c>_not</c> behind it.</param>
/// <param name="Value">For a size the number of KiB.</param>
/// <param name="Header">The name of the header, if the field is one.</param>
public sealed record SogoFilterTest(string Field, string Operator, string Value, string? Header = null);
