using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cowlook.Contracts;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(BootstrapResponse))]
[JsonSerializable(typeof(SignOutResponse))]
[JsonSerializable(typeof(AccountListResponse))]
[JsonSerializable(typeof(FolderListResponse))]
[JsonSerializable(typeof(FolderSummary))]
[JsonSerializable(typeof(FolderCreateRequest))]
[JsonSerializable(typeof(FolderChangeRequest))]
[JsonSerializable(typeof(FolderActionResponse))]
[JsonSerializable(typeof(MessageQuery))]
[JsonSerializable(typeof(MessageWindow))]
[JsonSerializable(typeof(MessageIdList))]
[JsonSerializable(typeof(MessageListResponse))]
[JsonSerializable(typeof(MessageDetail))]
[JsonSerializable(typeof(MessageBody))]
[JsonSerializable(typeof(TrustedSenderList))]
[JsonSerializable(typeof(TrustedSenderRequest))]
[JsonSerializable(typeof(ThreadResponse))]
[JsonSerializable(typeof(MessageBatchRequest))]
[JsonSerializable(typeof(MessageBatchResponse))]
[JsonSerializable(typeof(StateVector))]
[JsonSerializable(typeof(ChangeEvent))]
[JsonSerializable(typeof(SettingsDocument))]
[JsonSerializable(typeof(ViewSettingsPatch))]
[JsonSerializable(typeof(ClientErrorReport))]
[JsonSerializable(typeof(Problem))]
public sealed partial class CowlookJsonContext : JsonSerializerContext;
