namespace Cowlook.Core.Rendering;

/// <param name="Index">Matches data-cl-w on the link.</param>
/// <param name="Host">The real host, as A-label.</param>
public sealed record LinkWarning(int Index, LinkWarningReason Reason, string Host);
