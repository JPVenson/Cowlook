namespace Cowlook.Core.Dmarc;

/// <summary>The entry in the DNS with which the owner of a domain says what should happen to mail in its name, and who wants reports.</summary>
/// <param name="Reports">The addresses for reports like these, in lower case.</param>
public sealed record DmarcRecordText(string Text, string Policy, IReadOnlyList<string> Reports)
{
    /// <returns>Null if the text is no such entry.</returns>
    public static DmarcRecordText? Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var tags = text.Split(';').Select(part => part.Split('=', 2)).Where(part => part.Length == 2).Select(part => (Name: part[0].Trim().ToLowerInvariant(), Value: part[1].Trim())).ToArray();
        if (tags is not [("v", "DMARC1"), ..])
        {
            return null;
        }

        var reports = tags.FirstOrDefault(tag => tag.Name == "rua").Value ?? "";
        return new(text, tags.FirstOrDefault(tag => tag.Name == "p").Value?.ToLowerInvariant() is ("quarantine" or "reject") and var policy ? policy : "none",
            [.. reports.Split(',').Select(uri => uri.Trim()).Where(uri => uri.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
                .Select(uri => Uri.UnescapeDataString(uri["mailto:".Length..].Split('!')[0]).Trim().ToLowerInvariant()).Where(address => address.Contains('@'))]);
    }
}
