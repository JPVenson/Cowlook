using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Services;

/// <summary>What the keys of Gmail are called in Outlook, whose keys the mail page knows.</summary>
internal static class GmailKeys
{
    /// <returns>The same keys if they mean the same in both.</returns>
    public static KeyboardEventArgs Translate(KeyboardEventArgs args) => args.CtrlKey || args.MetaKey || args.AltKey ? args : args.Key switch
    {
        "c" => As("n"),
        "j" => As("ArrowDown"),
        "k" => As("ArrowUp"),
        "#" => As("Delete"),
        "!" => As("j"),
        "s" => As("Insert"),
        "u" => As("Escape"),
        "I" => As("q"),
        "U" => As("u"),

        // These mean something else in Outlook, and nothing in Gmail.
        "n" or "q" => As(""),
        _ => args
    };

    /// <summary>Without Shift, because some of these signs need it on some keyboards and mean no more with it.</summary>
    private static KeyboardEventArgs As(string key) => new() { Key = key, Code = key };
}
