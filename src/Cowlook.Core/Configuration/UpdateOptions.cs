namespace Cowlook.Core.Configuration;

/// <summary>The daily look for a newer version (D-117).</summary>
/// <param name="Image">Whose tags are the versions. Null if neither the build nor the operator names it, and then nobody is asked.</param>
public sealed record UpdateOptions(bool IsEnabled, ImageReference? Image);
