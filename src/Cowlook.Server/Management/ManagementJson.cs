using System.Text.Json;
using System.Text.Json.Serialization;
using Cowlook.Core.Broker;
using Cowlook.Server.Services.Operations;

namespace Cowlook.Server.Management;

/// <summary>How server and command line talk to each other. Both are the same build, so this is no contract.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SystemStatus))]
[JsonSerializable(typeof(IReadOnlyList<PersonStatus>))]
[JsonSerializable(typeof(PeopleRequest))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(SweepResult))]
internal sealed partial class ManagementJson : JsonSerializerContext;
