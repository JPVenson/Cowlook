using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cowlook.Core.Rules;

/// <summary>Writes the id as a plain UUID.</summary>
public sealed class RuleIdJsonConverter : JsonConverter<RuleId>
{
    public override RuleId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => new(reader.GetGuid());

    public override void Write(Utf8JsonWriter writer, RuleId value, JsonSerializerOptions options) => writer.WriteStringValue(value.Value);
}
