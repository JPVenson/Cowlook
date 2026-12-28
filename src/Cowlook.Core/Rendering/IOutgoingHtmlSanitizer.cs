namespace Cowlook.Core.Rendering;

/// <summary>Cleans what an editor produced before it is stored or sent (D-34). Colours made for a dark display are taken back.</summary>
public interface IOutgoingHtmlSanitizer
{
    OutgoingHtml Sanitize(string html, OutgoingHtmlOptions options);
}
