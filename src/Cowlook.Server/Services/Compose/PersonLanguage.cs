using System.Globalization;

namespace Cowlook.Server.Services.Compose;

/// <summary>Writes texts in the language of a person. The browser knows it, the server does not.</summary>
internal static class PersonLanguage
{
    /// <param name="language"><c>de</c> or <c>en</c>. With anything else that of the request stays.</param>
    public static T Use<T>(string? language, Func<CultureInfo, T> write)
    {
        var before = CultureInfo.CurrentUICulture;
        var culture = language switch { "de" => CultureInfo.GetCultureInfo("de-DE"), "en" => CultureInfo.GetCultureInfo("en-GB"), _ => before };
        try
        {
            CultureInfo.CurrentUICulture = culture;
            return write(culture);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}
