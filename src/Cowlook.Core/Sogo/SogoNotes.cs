namespace Cowlook.Core.Sogo;

/// <summary>Where something works a little differently in cowlook. Whoever takes it over is told so before.</summary>
public static class SogoNotes
{
    /// <summary>A text that had to be all of a header is now enough as a part of it.</summary>
    public const string Contains = "contains";

    /// <summary>What was thrown away at once goes into the trash.</summary>
    public const string ToTrash = "to-trash";

    /// <summary>It needs a folder that does not exist yet and is made then, as SOGo does it.</summary>
    public const string NewFolder = "new-folder";

    /// <summary>A message that is sent on also stays here.</summary>
    public const string KeepsCopy = "keeps-copy";

    /// <summary>It runs as the last rule, because earlier ones can keep a message from it.</summary>
    public const string AsRule = "as-rule";

    /// <summary>The subject named that of the message, and the mail server now writes its own.</summary>
    public const string Subject = "subject";

    /// <summary>It was for some hours or days of the week. The text is there, switched off.</summary>
    public const string Hours = "hours";

    /// <summary>Mail is not thrown away during the absence any more.</summary>
    public const string KeepsMail = "keeps-mail";

    /// <summary>Its time is over, or it was switched off. The text is there, switched off.</summary>
    public const string Off = "off";
}
