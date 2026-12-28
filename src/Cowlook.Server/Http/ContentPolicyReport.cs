using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cowlook.Server.Http;

/// <summary>What a browser sends to the <c>report-uri</c> of a content security policy. Every member can be missing.</summary>
public sealed record ContentPolicyReport(string? DocumentUri, string? EffectiveDirective, string? ViolatedDirective, string? BlockedUri, string? SourceFile, int? LineNumber)
{
    public const string ContentType = "application/csp-report";
    public const string Path = "/reports/csp";
    public const int MaxBytes = 8 * 1024;
}

internal sealed record ContentPolicyReportEnvelope([property: JsonPropertyName("csp-report")] ContentPolicyReport? Report);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.KebabCaseLower, NumberHandling = JsonNumberHandling.AllowReadingFromString, MaxDepth = 4)]
[JsonSerializable(typeof(ContentPolicyReportEnvelope))]
internal sealed partial class ContentPolicyJson : JsonSerializerContext;
