using MimeKit.Tnef;

namespace Cowlook.Rendering.Mime;

/// <summary>
/// The files in a <c>winmail.dat</c>, the container in which Outlook sends attachments to people it takes for users of Exchange. Its text is
/// left alone, because the message itself has it as well.
/// </summary>
internal static class OutlookContainer
{
    /// <summary>Between the container and the number of a file in it, in the id of a part.</summary>
    public const char Separator = '!';

    /// <summary>A larger one stays a file to download. It has to be in memory to be read.</summary>
    private const int MaxBytes = 40 * 1024 * 1024;
    private const int MaxFiles = 200;

    public static bool Is(MimeNode node) => node.Kind == MimeNodeKind.Part
        && (node.MediaType is "application/ms-tnef" or "application/vnd.ms-tnef" || node.FileName?.Equals("winmail.dat", StringComparison.OrdinalIgnoreCase) == true);

    /// <returns>Empty if there is no file in it, or if it cannot be read. Then the container itself is shown.</returns>
    public static IReadOnlyList<ContainedFile> Read(Stream message, MimeNode node)
    {
        var bytes = PartContent.Read(message, node, MaxBytes + 1);
        if (bytes.Length > MaxBytes)
        {
            return [];
        }

        var files = new List<ContainedFile>();
        try
        {
            using var container = TnefMessage.Load(new MemoryStream(bytes, writable: false), new TnefOptions { MaxAttachments = MaxFiles, MaxTotalDataBytes = MaxBytes }, CancellationToken.None);
            foreach (var attachment in container.Attachments)
            {
                using var content = new MemoryStream();
                if (attachment.IsEmbeddedMessage)
                {
                    using var embedded = attachment.LoadEmbeddedMessage(CancellationToken.None);
                    using var inner = embedded.ConvertToMime(null, CancellationToken.None).Message;
                    inner.WriteTo(content);
                    files.Add(new(NameOf(attachment.FileName ?? embedded.Subject, ".eml"), "message/rfc822", content.ToArray(), IsMessage: true));
                }
                else if (attachment.HasContent)
                {
                    using var data = attachment.OpenRead();
                    data.CopyTo(content);
                    files.Add(new(NameOf(attachment.FileName, ""), attachment.MimeType?.ToLowerInvariant() ?? "application/octet-stream", content.ToArray(), IsMessage: false));
                }
            }
        }
        catch (Exception exception) when (exception is TnefException or IOException or FormatException or ArgumentException or InvalidOperationException or NotSupportedException or IndexOutOfRangeException or OverflowException)
        {
            // Written by a stranger. What could be read before the broken place is still worth something.
        }

        return files;
    }

    private static string NameOf(string? name, string extension) => AttachmentName.Clean(name) is { Length: > 0 } clean ? AttachmentName.Clean(clean + extension) : $"attachment{extension}";

    public sealed record ContainedFile(string Name, string MediaType, byte[] Content, bool IsMessage);
}
