using System.Globalization;
using System.Text;

namespace Cowlook.Rendering.Html;

/// <summary>
/// The styles cowlook adds to a document for the frame. All selectors have zero specificity, so that every rule of the sender
/// wins. The dark values are those of specs/ui-01 (D-78).
/// </summary>
internal static class FrameStyle
{
    public const string Reset = """
        :where(html){background-color:#ffffff;color:#000000;color-scheme:light}
        :where(html[data-cl-theme="dark"]){background-color:#292929;color:#ffffff;color-scheme:dark}
        :where(body){margin:0;font-family:Aptos,Calibri,"Segoe UI","Helvetica Neue",Arial,sans-serif;font-size:15px;line-height:1.45;overflow-wrap:break-word}
        :where(a:any-link){color:#0f6cbd}
        :where(html[data-cl-theme="dark"] a:any-link){color:#479ef5}
        :where(blockquote){margin:0 0 0 4px;padding-left:12px;border-left:2px solid #8a8a8a}
        :where(img){border:0}
        :where(html:not([data-cl-images="on"]) img[data-cl-r]:not([src])){outline:1px dashed #8a8a8a;outline-offset:-1px}
        """;

    /// <summary>The backgrounds of attributes, and the addresses the host already supplied.</summary>
    public static string WriteGenerated(IEnumerable<int> backgroundAttributes, IEnumerable<KeyValuePair<int, string>> addresses)
    {
        var target = new StringBuilder();
        foreach (var index in backgroundAttributes.Order())
        {
            target.Append(CultureInfo.InvariantCulture,
                $":where([data-cl-b=\"{index}\"]){{background-image:var({CssReference.PropertyName(index)}, none)}}\n");
        }

        foreach (var (index, address) in addresses.OrderBy(item => item.Key))
        {
            target.Append(CultureInfo.InvariantCulture, $":where(html){{{CssReference.PropertyName(index)}:url(\"{address}\")}}\n");
        }

        return target.ToString();
    }
}
