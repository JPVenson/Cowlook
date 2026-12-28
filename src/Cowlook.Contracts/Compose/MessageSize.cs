namespace Cowlook.Contracts;

/// <summary>
/// How much of the limit of a mail server a message takes. The browser asks before it uploads a file, the server before it accepts a
/// message. The estimate is never larger than the message, so nothing is refused that would have left; the mail server has the last word.
/// </summary>
public static class MessageSize
{
    // Files travel as lines of 76 letters with a line break. Each line holds 57 bytes.
    private const int LineBytes = 57;
    private const int LineLength = 78;

    /// <summary>What a file takes in a message, which is about a third more than on a disk.</summary>
    public static long OfFile(long bytes) => ((bytes + 2) / 3 * 4) + (2 * ((bytes + LineBytes - 1) / LineBytes));

    public static long Of(string html, IEnumerable<long> files) => html.Length + files.Sum(OfFile);

    /// <summary>The size of the largest file that fits into what is left.</summary>
    public static long FileFor(long room) => Math.Max(0, room / LineLength * LineBytes);
}
