using Cowlook.Client.Core.Services;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Common;

/// <summary>Files of a field of the browser.</summary>
internal static class BrowserFiles
{
    public static LocalFile ToLocal(this IBrowserFile file) => new(file.Name, file.Size, token => ReadAsync(file, token));

    private static async Task<byte[]?> ReadAsync(IBrowserFile file, CancellationToken cancellationToken)
    {
        try
        {
            using var content = new MemoryStream();
            await using var stream = file.OpenReadStream(file.Size, cancellationToken);
            await stream.CopyToAsync(content, cancellationToken);
            return content.ToArray();
        }
        catch (Exception exception) when (exception is IOException or JSException or InvalidOperationException)
        {
            // A folder, or a file that somebody has deleted meanwhile.
            return null;
        }
    }
}
