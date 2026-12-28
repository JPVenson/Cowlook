using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal static class DocumentColumn
{
    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Stores a record as <c>jsonb</c>. It is written and read as a whole and never compared.</summary>
    public static PropertyBuilder<TValue> HasDocument<TValue>(this PropertyBuilder<TValue> property) =>
        property.HasColumnType("jsonb").HasConversion(
            value => JsonSerializer.Serialize(value, Json),
            json => JsonSerializer.Deserialize<TValue>(json, Json)!,
            new ValueComparer<TValue>((left, right) => ReferenceEquals(left, right), value => value!.GetHashCode(), value => value));
}
