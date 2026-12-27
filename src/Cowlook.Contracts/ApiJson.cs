using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cowlook.Contracts;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(BootstrapResponse))]
[JsonSerializable(typeof(SettingsDocument))]
[JsonSerializable(typeof(ViewSettingsPatch))]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(DemoQuery))]
[JsonSerializable(typeof(DemoWindow))]
[JsonSerializable(typeof(DemoFolders))]
[JsonSerializable(typeof(DemoMessageAction))]
[JsonSerializable(typeof(DemoMessageActionResult))]
[JsonSerializable(typeof(DemoUndoAction))]
public sealed partial class ApiJson : JsonSerializerContext;
