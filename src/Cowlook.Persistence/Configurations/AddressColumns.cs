using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal static class AddressColumns
{
    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Stores a list of addresses as <c>jsonb</c>. It is written once and read as a whole.</summary>
    public static PropertyBuilder<AddressColumn[]> HasAddresses(this PropertyBuilder<AddressColumn[]> property) =>
        property.HasColumnType("jsonb").HasConversion(
            list => JsonSerializer.Serialize(list, Json),
            json => JsonSerializer.Deserialize<AddressColumn[]>(json, Json)!,
            new ValueComparer<AddressColumn[]>((left, right) => left!.SequenceEqual(right!), list => list.Length, list => list));
}
