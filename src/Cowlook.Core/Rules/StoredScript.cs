namespace Cowlook.Core.Rules;

/// <summary>A version of cowlook's script outside the mail server.</summary>
/// <param name="WrittenByCowlook">
/// False for a version another program had changed. It is kept as text and cannot be restored.
/// </param>
public sealed record StoredScript(ReadOnlyMemory<byte> Content, bool WrittenByCowlook);
