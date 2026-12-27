using System.Text;
using Cowlook.Core.Configuration;

namespace Cowlook.Server.Configuration;

/// <summary>The one place where the server reads a secret from its file.</summary>
internal static class SecretReader
{
    private const int MaxBytes = 64 * 1024;

    /// <returns>The secret, or null if the file is missing, unreadable, empty or too large.</returns>
    public static string? TryRead(SecretFile secret)
    {
        try
        {
            var file = new FileInfo(secret.Path);
            if (file is not { Exists: true, Length: > 0 and <= MaxBytes })
            {
                return null;
            }

            // One line break at the end belongs to the editor. Any other white space belongs to the secret.
            var text = File.ReadAllText(secret.Path, Encoding.UTF8);
            text = text.EndsWith('\n') ? text[..^1] : text;
            text = text.EndsWith('\r') ? text[..^1] : text;
            return text.Length == 0 ? null : text;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string Read(SecretFile secret) =>
        TryRead(secret) ?? throw new InvalidOperationException($"The file of {secret.Key} can no longer be read.");
}
