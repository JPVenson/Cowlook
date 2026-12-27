using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cowlook.Persistence.Configurations;

internal static class JsonColumn
{
    /// <summary>Stores a map as <c>jsonb</c>. It is read and written as a whole.</summary>
    public static void HasJsonColumn<TValue>(this PropertyBuilder<Dictionary<string, TValue>> property)
        where TValue : notnull =>
        property.HasColumnType("jsonb").HasConversion(
            map => JsonSerializer.Serialize(map, JsonSerializerOptions.Default),
            json => JsonSerializer.Deserialize<Dictionary<string, TValue>>(json, JsonSerializerOptions.Default)!,
            new ValueComparer<Dictionary<string, TValue>>(
                (left, right) => ReferenceEquals(left, right)
                    || (left != null && right != null && left.Count == right.Count && !left.Except(right).Any()),
                map => map.Aggregate(0, (hash, pair) => hash ^ HashCode.Combine(pair.Key, pair.Value)),
                map => new Dictionary<string, TValue>(map)));
}
