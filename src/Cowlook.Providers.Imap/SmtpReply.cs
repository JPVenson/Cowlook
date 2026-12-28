namespace Cowlook.Providers.Imap;

/// <param name="Text">All lines, without their codes.</param>
internal sealed record SmtpReply(int Code, string Text)
{
    private const int MaxLength = 300;

    public bool IsPositive => Code is >= 200 and < 400;

    public bool IsTemporary => Code is >= 400 and < 500;

    /// <summary>For people: no control characters and not endless.</summary>
    public string Display
    {
        get
        {
            var text = new string([.. $"{Code} {Text}".Select(sign => char.IsControl(sign) ? ' ' : sign)]);
            return text.Length > MaxLength ? text[..MaxLength] : text;
        }
    }

    /// <summary>The extended status code, for example 5.7.1.</summary>
    public bool HasStatus(string prefix) => Text.StartsWith(prefix, StringComparison.Ordinal);
}
