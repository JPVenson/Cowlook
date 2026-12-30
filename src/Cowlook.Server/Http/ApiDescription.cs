using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Contracts;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Cowlook.Server.Http;

/// <summary>
/// Completes the generated OpenAPI document with what the generator cannot know: headers, the session cookie,
/// problem codes, operation names and the validation attributes of record parameters.
/// </summary>
internal static class ApiDescription
{
    public const string DocumentName = "v1";

    private const string CookieScheme = "session";

    private static readonly Dictionary<string, string> RouteNames = typeof(Routes).GetFields()
        .Where(field => field.Name is not (nameof(Routes.ApiPrefix) or nameof(Routes.Login) or nameof(Routes.SignedOut)))
        .ToDictionary(field => (string)field.GetRawConstantValue()!, field => field.Name, StringComparer.Ordinal);

    public static void Configure(OpenApiOptions options)
    {
        options.ShouldInclude = description => description.ActionDescriptor.EndpointMetadata.OfType<ApiEndpointAttribute>().Any();
        options.AddDocumentTransformer(DescribeDocument);
        options.AddOperationTransformer(DescribeOperationAsync);
        options.AddSchemaTransformer(DescribeSchema);
    }

    private static Task DescribeDocument(
        OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Info = new()
        {
            Title = "cowlook unified API",
            Version = DocumentName,
            Description = "Members with the value null are not written. A request with an unknown member is refused; "
                + "a client ignores unknown members of an answer."
        };
        document.Servers = [];
        document.Components ??= new();

        // Left over from bodies that are described by RequestBodyAttribute.
        document.Components.Schemas?.Remove(nameof(JsonElement));
        document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
        {
            [CookieScheme] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Cookie, Name = SessionCookie.Name
            }
        };
        return Task.CompletedTask;
    }

    private static async Task DescribeOperationAsync(
        OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        var use = metadata.OfType<SessionUseAttribute>().LastOrDefault()?.Use ?? SessionUse.Principal;

        // Named after its route constant. The method belongs to the name, because one path can have several.
        var route = context.Description.RelativePath![(Routes.ApiPrefix.Length + 1)..];
        operation.OperationId = $"{context.Description.HttpMethod!.ToLowerInvariant()}{NameOf(route)}";

        operation.Parameters ??= [];
        AddHeader(operation, ApiHeaders.Client, isRequired: true, "Build id of the client.");
        AddHeader(operation, ApiHeaders.Principal, isRequired: use == SessionUse.Principal, "The principal the client works for.");
        if (metadata.OfType<AcceptsIfMatchAttribute>().LastOrDefault() is { } condition)
        {
            AddHeader(operation, "If-Match", condition.IsRequired, "ETags the caller accepts.");
        }

        if (use != SessionUse.Optional)
        {
            operation.Security =
                [new() { [new OpenApiSecuritySchemeReference(CookieScheme, context.Document)] = [] }];
        }

        if (metadata.OfType<RequestBodyAttribute>().LastOrDefault() is { } body)
        {
            var schema = await context.GetOrCreateSchemaAsync(body.Type, cancellationToken: cancellationToken);
            operation.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content = new Dictionary<string, IOpenApiMediaType> { ["application/json"] = new OpenApiMediaType { Schema = schema } }
            };
        }

        await DescribeProblemsAsync(operation, context, CodesOf(metadata, use), cancellationToken);
    }

    /// <summary>One item is called like its collection without the s, and what belongs to an item has a constant of its own.</summary>
    private static string SingularOf(string name) => name switch
    {
        nameof(Routes.People) => "Person",
        _ when name.EndsWith("sses", StringComparison.Ordinal) || name.EndsWith("ches", StringComparison.Ordinal) => name[..^2],
        _ when name.EndsWith("ies", StringComparison.Ordinal) => $"{name[..^3]}y",
        _ => name.TrimEnd('s')
    };

    private static string NameOf(string route) => route.LastIndexOf('}') switch
    {
        < 0 => RouteNames[route],
        var end when end == route.Length - 1 => SingularOf(RouteNames[route[..route.LastIndexOf("/{", StringComparison.Ordinal)].Split("}/")[^1]]),
        var end => RouteNames[route[(end + 2)..]]
    };

    private static IEnumerable<string> CodesOf(IList<object> metadata, SessionUse use)
    {
        IEnumerable<string> everywhere =
            [ProblemCodes.CsrfRejected, ProblemCodes.PrincipalChanged, ProblemCodes.RateLimited, ProblemCodes.InternalError];
        return everywhere
            .Concat(use == SessionUse.Optional ? [] : [ProblemCodes.Unauthenticated])
            .Concat(metadata.OfType<ProblemsAttribute>().SelectMany(problems => problems.Codes))
            .Distinct(StringComparer.Ordinal);
    }

    private static async Task DescribeProblemsAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context,
        IEnumerable<string> codes, CancellationToken cancellationToken)
    {
        var schema = await context.GetOrCreateSchemaAsync(typeof(Problem), cancellationToken: cancellationToken);
        context.Document!.AddComponent(nameof(Problem), schema);
        var responses = operation.Responses ??= [];
        foreach (var group in codes.GroupBy(code => ProblemCatalog.Entries[code].Status).OrderBy(group => group.Key))
        {
            responses[$"{group.Key}"] = new OpenApiResponse
            {
                Description = string.Join(", ", group.Order(StringComparer.Ordinal).Select(code => $"`{code}`")),
                Content = new Dictionary<string, IOpenApiMediaType>
                {
                    ["application/problem+json"] = new OpenApiMediaType
                    {
                        Schema = new OpenApiSchemaReference(nameof(Problem), context.Document)
                    }
                }
            };
        }
    }

    private static void AddHeader(OpenApiOperation operation, string name, bool isRequired, string description) =>
        operation.Parameters!.Add(new OpenApiParameter
        {
            Name = name,
            In = ParameterLocation.Header,
            Required = isRequired,
            Description = description,
            Schema = new OpenApiSchema { Type = JsonSchemaType.String }
        });

    /// <summary>Contract records carry their validation attributes on parameters, where the generator does not look.</summary>
    private static Task DescribeSchema(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.JsonPropertyInfo?.AssociatedParameter?.AttributeProvider is not { } parameter)
        {
            return Task.CompletedTask;
        }

        foreach (var attribute in parameter.GetCustomAttributes(typeof(ValidationAttribute), inherit: true))
        {
            switch (attribute)
            {
                case StringLengthAttribute length:
                    schema.MaxLength = length.MaximumLength;
                    schema.MinLength = length.MinimumLength > 0 ? length.MinimumLength : null;
                    break;
                case AllowedValuesAttribute allowed:
                    schema.Enum = [.. allowed.Values.Select(value => value is int number ? JsonValue.Create(number) : JsonValue.Create((string)value!))];
                    break;
                case IdListAttribute ids:
                    (schema.MinItems, schema.MaxItems, schema.UniqueItems) = (1, ids.Maximum, true);
                    break;
                case RangeAttribute range:
                    schema.Minimum = Convert.ToString(range.Minimum, System.Globalization.CultureInfo.InvariantCulture);
                    break;
            }
        }

        return Task.CompletedTask;
    }
}
