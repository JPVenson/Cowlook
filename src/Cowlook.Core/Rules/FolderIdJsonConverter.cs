using System.Text.Json;
using System.Text.Json.Serialization;
using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Rules;

/// <summary>Writes the id as a plain UUID.</summary>
public sealed class FolderIdJsonConverter : JsonConverter<FolderId>
{
    public override FolderId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => new(reader.GetGuid());

    public override void Write(Utf8JsonWriter writer, FolderId value, JsonSerializerOptions options) => writer.WriteStringValue(value.Value);
}
