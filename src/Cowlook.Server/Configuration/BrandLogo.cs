using System.Security.Cryptography;
using System.Text;

namespace Cowlook.Server.Configuration;

/// <summary>A logo of the organisation, read whole from the directory <c>Ui:BrandingDirectory</c>.</summary>
/// <param name="ContentType">From the name of the file, and the content has to fit.</param>
/// <param name="Version">Changes with the content, so that browsers can keep the picture.</param>
internal sealed record BrandLogo(string ContentType, byte[] Content, string Version)
{
    public const string Key = "Cowlook:Ui:BrandingDirectory";
    public const string Name = "logo", DarkName = "logo-dark";
    private const int MaxSize = 256 << 10;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

    /// <returns>The logo, or what is wrong with its file. Neither of them if there is no file.</returns>
    public static (BrandLogo? Logo, string? Error) Read(string directory, string name)
    {
        try
        {
            if (!Directory.Exists(directory))
            {
                return (null, $"{directory} is no directory cowlook can see");
            }

            foreach (var (extension, type) in new[] { ("svg", "image/svg+xml"), ("png", "image/png") })
            {
                var path = Path.Combine(directory, $"{name}.{extension}");
                if (!File.Exists(path))
                {
                    continue;
                }

                if (new FileInfo(path).Length > MaxSize)
                {
                    return (null, $"{path} must have at most 256 KiB");
                }

                var content = File.ReadAllBytes(path);
                var isOfItsType = extension == "png" ? content.AsSpan().StartsWith(PngSignature) : Encoding.UTF8.GetString(content).Contains("<svg", StringComparison.Ordinal);
                return isOfItsType ? (new(type, content, VersionOf(content)), null) : (null, $"{path} is no picture of the type {extension.ToUpperInvariant()}");
            }

            return (null, null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return (null, $"the logo in {directory} cannot be read");
        }
    }

    public static string VersionOf(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content))[..12];
}
