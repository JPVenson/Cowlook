using System.Text.Json.Serialization;
using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Script;

/// <summary>
/// Format of the model block. A change here changes stored scripts: raise <see cref="SieveGenerator.Version"/> and keep old
/// blocks readable. A new member that is null is not written, so it leaves the scripts without it as they are.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    AllowDuplicateProperties = false,
    MaxDepth = 16)]
[JsonSerializable(typeof(ScriptHeader))]
[JsonSerializable(typeof(ScriptFolders))]
[JsonSerializable(typeof(ScriptReply))]
[JsonSerializable(typeof(ScriptPrevious))]
[JsonSerializable(typeof(SpamGuard))]
[JsonSerializable(typeof(OwnAddresses))]
[JsonSerializable(typeof(MailForwarding))]
[JsonSerializable(typeof(MailRule))]
[JsonSerializable(typeof(RuleSet))]
internal sealed partial class ScriptJsonContext : JsonSerializerContext;
