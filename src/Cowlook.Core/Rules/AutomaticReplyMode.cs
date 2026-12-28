using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

[JsonConverter(typeof(JsonStringEnumConverter<AutomaticReplyMode>))]
public enum AutomaticReplyMode
{
    [JsonStringEnumMemberName("disabled")]
    Disabled,

    [JsonStringEnumMemberName("alwaysEnabled")]
    AlwaysEnabled,

    /// <summary>Only between <see cref="AutomaticReply.Start"/> and <see cref="AutomaticReply.End"/>.</summary>
    [JsonStringEnumMemberName("scheduled")]
    Scheduled
}
