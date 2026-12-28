namespace Cowlook.Rendering.Html;

/// <summary>A function of the host failed. This is a bug and reaches the caller.</summary>
internal sealed class HostAddressException(string message, Exception? inner = null) : InvalidOperationException(message, inner);
