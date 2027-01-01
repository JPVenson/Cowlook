namespace Cowlook.Core.Sogo;

/// <param name="Method"><c>fileinto</c>, <c>addflag</c>, <c>redirect</c>, <c>keep</c>, <c>discard</c>, <c>stop</c>, <c>reject</c> or <c>notify</c>.</param>
/// <param name="Argument">A folder, a flag such as <c>seen</c>, an address or a text.</param>
public sealed record SogoFilterAction(string Method, string? Argument = null);
