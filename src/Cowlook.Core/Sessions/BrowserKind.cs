using Cowlook.Contracts;

namespace Cowlook.Core.Sessions;

/// <summary>
/// Browser and system in a few known words. The header they come from is written by whoever sends it and describes a device closely, so only
/// these codes are stored. They help people to recognise their own browsers and decide nothing.
/// </summary>
/// <param name="Browser">One of <see cref="BrowserCodes"/>, or null without a header.</param>
/// <param name="System">One of <see cref="SystemCodes"/>, or null without a header.</param>
public sealed record BrowserKind(string? Browser, string? System)
{
    // The order matters: nearly every browser also calls itself Chrome and Safari, and those on a telephone also name the system below it.
    private static readonly (string Token, string Code)[] Browsers =
    [
        ("Edg/", BrowserCodes.Edge), ("EdgA/", BrowserCodes.Edge), ("EdgiOS/", BrowserCodes.Edge), ("Edge/", BrowserCodes.Edge),
        ("OPR/", BrowserCodes.Other), ("OPT/", BrowserCodes.Other), ("SamsungBrowser/", BrowserCodes.Other), ("Vivaldi/", BrowserCodes.Other), ("YaBrowser/", BrowserCodes.Other),
        ("Seamonkey/", BrowserCodes.Other), ("DuckDuckGo/", BrowserCodes.Other),
        ("Firefox/", BrowserCodes.Firefox), ("FxiOS/", BrowserCodes.Firefox),
        ("Chrome/", BrowserCodes.Chrome), ("CriOS/", BrowserCodes.Chrome), ("Chromium/", BrowserCodes.Chrome),
        ("Safari/", BrowserCodes.Safari)
    ];

    private static readonly (string Token, string Code)[] Systems =
    [
        ("iPhone", SystemCodes.IPhone), ("iPad", SystemCodes.IPad), ("Android", SystemCodes.Android), ("Windows Phone", SystemCodes.Other),
        ("Windows", SystemCodes.Windows), ("Macintosh", SystemCodes.MacOs), ("CrOS", SystemCodes.Other), ("Linux", SystemCodes.Linux)
    ];

    public static BrowserKind Read(string? userAgent) => string.IsNullOrWhiteSpace(userAgent)
        ? new(Browser: null, System: null)
        : new(Find(userAgent, Browsers, BrowserCodes.Other), Find(userAgent, Systems, SystemCodes.Other));

    private static string Find(string text, (string Token, string Code)[] known, string otherwise)
    {
        foreach (var (token, code) in known)
        {
            if (text.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return code;
            }
        }

        return otherwise;
    }
}
