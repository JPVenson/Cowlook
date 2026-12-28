namespace Cowlook.Core.Rendering;

/// <summary>Reads the structure of a raw message without rendering it. Streams have to be seekable and are left open.</summary>
public interface IMessageReader
{
    MessageContent Read(Stream message);

    /// <summary>Who wrote it to whom, when and about what. Empty for something that is no message.</summary>
    MessageLetterhead ReadLetterhead(Stream message);

    /// <summary>The first words of the message on one line, at most <see cref="RenderingLimits.MaxPreviewLength"/> characters.</summary>
    string ReadPreview(Stream message);

    /// <summary>The same for the beginning of a body part, which may be cut anywhere.</summary>
    string GetPreview(BodyPart body);

    /// <summary>
    /// Opens the decoded content of a part, or returns null if there is none. An embedded message is returned as it is. The
    /// result reads from <paramref name="message"/>, so only one part can be read at a time.
    /// </summary>
    Stream? OpenPart(Stream message, string partId);
}
