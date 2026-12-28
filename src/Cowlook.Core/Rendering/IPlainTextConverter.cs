namespace Cowlook.Core.Rendering;

/// <summary>Turns what an editor produced into the text a message without formatting has, and back into what the editor shows.</summary>
public interface IPlainTextConverter
{
    /// <summary>The text people read who do not look at the HTML of a message. Quotes begin with <c>&gt;</c>.</summary>
    string ToText(string html);

    /// <summary>One block for each line, without any formatting. <see cref="ToText"/> gives the same text again.</summary>
    string ToHtml(string text);
}
