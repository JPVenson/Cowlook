using System.Text.Json.Nodes;

namespace Cowlook.Integration.Tests;

/// <summary>The OpenAPI document of the running server, as the list of everything a test has to cover.</summary>
internal sealed class ApiDocument(JsonNode root)
{
    /// <summary>The document of the shared server, development endpoints included.</summary>
    public static ApiDocument Current { get; set; } = null!;

    public IReadOnlyList<Operation> Operations { get; } =
        [.. from path in root["paths"]!.AsObject()
            from operation in path.Value!.AsObject()
            select new Operation(root, operation.Key.ToUpperInvariant(), path.Key, operation.Value!)];

    public Operation? Find(string method, string path) =>
        Operations.SingleOrDefault(operation => operation.Method == method && Matches(operation.Path.Split('/'), path.Split('/')));

    /// <summary>Whether a real path, or a template with constraints, belongs to a path of the document.</summary>
    private static bool Matches(string[] template, string[] path) => template.Length == path.Length
        && template.Zip(path).All(pair => pair.First == pair.Second || (pair.First.StartsWith('{') && !pair.Second.Contains('.', StringComparison.Ordinal)));

    internal sealed record Operation(JsonNode Root, string Method, string Path, JsonNode Node)
    {
        public string Id => (string)Node["operationId"]!;

        public bool NeedsSession => Node["security"] is not null;

        /// <summary>Reads are GET and the queries that need a body.</summary>
        public bool IsRead => Method == "GET" || Path.EndsWith("/query", StringComparison.Ordinal) || Path.EndsWith("/search", StringComparison.Ordinal) || Path.EndsWith("/get", StringComparison.Ordinal) || Path.EndsWith("/count", StringComparison.Ordinal);

        public JsonNode? Body => Resolve(Node["requestBody"]?["content"]?["application/json"]?["schema"]);

        /// <summary>Names of query and path parameters with the schema of each.</summary>
        public IEnumerable<(string Name, JsonNode Schema)> Parameters =>
            from parameter in Node["parameters"]!.AsArray()
            where (string)parameter!["in"]! != "header"
            select ((string)parameter["name"]!, Resolve(parameter["schema"])!);

        public IEnumerable<(string Name, JsonNode Schema)> BodyMembers =>
            from member in Body?["properties"]?.AsObject() ?? []
            select (member.Key, Resolve(member.Value)!);

        public bool Declares(int status, string code) =>
            ((string?)Node["responses"]?[$"{status}"]?["description"])?.Contains($"`{code}`", StringComparison.Ordinal) == true;

        public static bool IsId(JsonNode schema) => (string?)schema["format"] == "uuid" || (string?)schema["items"]?["format"] == "uuid";

        private JsonNode? Resolve(JsonNode? schema) => (string?)schema?["$ref"] is { } reference
            ? Root["components"]!["schemas"]![reference.Split('/')[^1]]
            : schema;
    }
}
