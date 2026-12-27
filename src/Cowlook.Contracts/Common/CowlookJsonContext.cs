using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cowlook.Contracts;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(BootstrapResponse))]
[JsonSerializable(typeof(SignOutResponse))]
[JsonSerializable(typeof(AccountListResponse))]
[JsonSerializable(typeof(FolderListResponse))]
[JsonSerializable(typeof(SettingsDocument))]
[JsonSerializable(typeof(ViewSettingsPatch))]
[JsonSerializable(typeof(ClientErrorReport))]
[JsonSerializable(typeof(IReadOnlyList<FieldError>))]
[JsonSerializable(typeof(DemoQuery))]
[JsonSerializable(typeof(DemoWindow))]
[JsonSerializable(typeof(DemoMessageAction))]
[JsonSerializable(typeof(DemoMessageActionResult))]
[JsonSerializable(typeof(DemoUndoAction))]
public sealed partial class CowlookJsonContext : JsonSerializerContext;
