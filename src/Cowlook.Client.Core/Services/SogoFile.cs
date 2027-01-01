using System.Net;
using System.Text.Json;

namespace Cowlook.Client.Core.Services;

/// <summary>
/// The page of SOGo with somebody's settings, saved as a file or copied. It also has the passwords of other accounts and a private key, so this
/// takes out what is needed here, in the browser, and the rest goes nowhere.
/// </summary>
public static class SogoFile
{
    private const string Identities = "SOGoMailIdentities";

    private static readonly string[] Wanted = ["SOGoSieveFilters", "Vacation", "Forward", "SOGoTimeZone", "SOGoMailUseSignatureOnNew", "SOGoMailUseSignatureOnReply"];
    private static readonly string[] OfIdentity = ["email", "fullName", "replyTo", "signature"];

    /// <returns>Null if these are no settings of SOGo.</returns>
    public static JsonElement? Read(string text)
    {
        // Some browsers save a page around it.
        var (start, end) = (text.IndexOf('{', StringComparison.Ordinal), text.LastIndexOf('}'));
        if (start < 0 || end < start)
        {
            return null;
        }

        var json = text[start..(end + 1)];
        try
        {
            using var settings = JsonDocument.Parse(text.TrimStart().StartsWith('<') ? WebUtility.HtmlDecode(json) : json);
            return Pick(settings.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement? Pick(JsonElement settings)
    {
        using var result = new MemoryStream();
        var hasContent = false;
        using (var writer = new Utf8JsonWriter(result))
        {
            writer.WriteStartObject();
            foreach (var name in Wanted)
            {
                if (settings.TryGetProperty(name, out var value))
                {
                    writer.WritePropertyName(name);
                    value.WriteTo(writer);
                    hasContent |= value.ValueKind is JsonValueKind.Array or JsonValueKind.Object;
                }
            }

            writer.WriteStartArray(Identities);
            foreach (var identity in FindIdentities(settings))
            {
                hasContent = true;
                writer.WriteStartObject();
                foreach (var name in OfIdentity)
                {
                    if (identity.TryGetProperty(name, out var value))
                    {
                        writer.WritePropertyName(name);
                        value.WriteTo(writer);
                    }
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return hasContent ? JsonElement.Parse(result.ToArray()) : null;
    }

    /// <summary>The page has the senders of the mailbox in the first account.</summary>
    private static IEnumerable<JsonElement> FindIdentities(JsonElement settings)
    {
        var own = settings.TryGetProperty(Identities, out var stored) ? stored : default;
        var account = settings.TryGetProperty("AuxiliaryMailAccounts", out var accounts) && accounts is { ValueKind: JsonValueKind.Array } && accounts.GetArrayLength() != 0 && accounts[0].ValueKind == JsonValueKind.Object
            && accounts[0].TryGetProperty("identities", out var shown) ? shown : default;
        return new[] { own, account }.Where(list => list.ValueKind == JsonValueKind.Array).SelectMany(list => list.EnumerateArray()).Where(identity => identity.ValueKind == JsonValueKind.Object);
    }
}
