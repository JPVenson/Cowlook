using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cowlook.Server.Management;

/// <summary>One line for each record, for other programs to read.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = false, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AuditLine))]
internal sealed partial class AuditJson : JsonSerializerContext;
