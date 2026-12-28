namespace Cowlook.Core.Rendering;

/// <summary>Remote content the sender asked for. The address stays on the server; the HTML carries the number only.</summary>
/// <param name="Index">Matches data-cl-r on an image, and the custom property --cl-u-{index} of a background.</param>
/// <param name="Target">An absolute http or https address, at most 8,192 characters, without user information.</param>
public sealed record RemoteReference(int Index, RemoteReferenceKind Kind, string Target);
