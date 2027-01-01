using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Xunit;

namespace Cowlook.Tests;

public sealed class ContractTests
{
    public static TheoryData<Type> ContractTypes => [.. typeof(Problem).Assembly.GetExportedTypes()
        .Where(type => !type.IsAbstract && !type.IsSubclassOf(typeof(Attribute)) && type != typeof(CowlookJsonContext))];

    [Theory]
    [MemberData(nameof(ContractTypes))]
    public void Every_contract_survives_the_journey_as_json(Type type)
    {
        // Generated metadata only. Without it the trimmed client could not read the type.
        var metadata = CowlookJsonContext.Default.GetTypeInfo(type);
        Assert.NotNull(metadata);
        var json = JsonSerializer.Serialize(Create(type), metadata);
        Assert.DoesNotContain("null", json, StringComparison.Ordinal);
        Assert.Equal(json, JsonSerializer.Serialize(JsonSerializer.Deserialize(json, metadata), metadata));
    }

    [Fact]
    public void Every_problem_code_has_a_status()
    {
        var codes = typeof(ProblemCodes).GetFields().Select(field => (string)field.GetRawConstantValue()!);
        Assert.Equal(codes.Order(StringComparer.Ordinal), ProblemCatalog.Entries.Keys.Order(StringComparer.Ordinal));
        Assert.All(ProblemCatalog.Entries.Values, entry => Assert.InRange(entry.Status, 400, 599));
    }

    /// <summary>Fills every member, so that a missing one would show.</summary>
    private static object Create(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string))
        {
            return "text";
        }

        if (type == typeof(Guid))
        {
            return Guid.CreateVersion7();
        }

        if (type == typeof(DateTimeOffset))
        {
            return DateTimeOffset.UnixEpoch.AddDays(1);
        }

        if (type == typeof(DateOnly))
        {
            return new DateOnly(2026, 12, 28);
        }

        if (type == typeof(System.Text.Json.JsonElement))
        {
            return System.Text.Json.JsonElement.Parse("""{"any":["thing",1]}""");
        }

        if (type.IsPrimitive)
        {
            return Convert.ChangeType(1, type, System.Globalization.CultureInfo.InvariantCulture);
        }

        if (type.IsGenericType)
        {
            var arguments = type.GetGenericArguments();
            var collection = (System.Collections.IList?)null;
            if (arguments.Length == 1)
            {
                collection = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(arguments))!;
                collection.Add(Create(arguments[0]));
                return collection;
            }

            var map = (System.Collections.IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(arguments))!;
            map.Add(Create(arguments[0]), Create(arguments[1]));
            return map;
        }

        var constructor = Assert.Single(type.GetConstructors());
        return constructor.Invoke([.. constructor.GetParameters().Select(parameter => Create(parameter.ParameterType))]);
    }
}
