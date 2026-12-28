using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

[JsonConverter(typeof(JsonStringEnumConverter<RecipientScope>))]
public enum RecipientScope
{
    [JsonStringEnumMemberName("to")]
    To,

    [JsonStringEnumMemberName("cc")]
    Cc,

    [JsonStringEnumMemberName("toOrCc")]
    ToOrCc,

    [JsonStringEnumMemberName("notTo")]
    NotTo,

    /// <summary>In To, and nobody else is in To or Cc.</summary>
    [JsonStringEnumMemberName("only")]
    Only
}
