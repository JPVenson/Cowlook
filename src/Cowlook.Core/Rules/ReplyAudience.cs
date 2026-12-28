using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>Who outside the account's own domains gets an automatic reply.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ReplyAudience>))]
public enum ReplyAudience
{
    [JsonStringEnumMemberName("all")]
    All,

    [JsonStringEnumMemberName("none")]
    None
}
