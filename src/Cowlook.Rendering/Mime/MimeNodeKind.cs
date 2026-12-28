namespace Cowlook.Rendering.Mime;

internal enum MimeNodeKind
{
    Part,
    Multipart,

    /// <summary>An embedded message. Its parts belong to it and not to the message around it.</summary>
    Message
}
