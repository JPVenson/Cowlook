using System.Text.Json;
using System.Text.Json.Serialization;
using Cowlook.Contracts;
using Cowlook.Core.Broker;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>What server and broker say to each other (plan/00-r1-core, section 3.3).</summary>
internal sealed record SignInRequest(string Code, IReadOnlyList<string> Held);

internal sealed record SyncRequest(IReadOnlyList<string> Held);

/// <param name="Reason">Why a sign-in is refused, a constant of <see cref="Contracts.SignInReasons"/>.</param>
internal sealed record Refusal(string Reason);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SignInRequest))]
[JsonSerializable(typeof(SyncRequest))]
[JsonSerializable(typeof(Refusal))]
[JsonSerializable(typeof(BrokerSignIn))]
[JsonSerializable(typeof(GrantSync))]
[JsonSerializable(typeof(GrantCheck))]
[JsonSerializable(typeof(MailboxDetails))]
[JsonSerializable(typeof(IReadOnlyList<QuarantinedMessage>))]
[JsonSerializable(typeof(QuarantinedContent))]
[JsonSerializable(typeof(IReadOnlyList<TemporaryAddress>))]
[JsonSerializable(typeof(TemporaryAddressTerm))]
[JsonSerializable(typeof(IReadOnlyList<BookableRoom>))]
[JsonSerializable(typeof(MailFetchList))]
[JsonSerializable(typeof(MailFetchRequest))]
[JsonSerializable(typeof(MailFetchPatch))]
[JsonSerializable(typeof(MailProtection))]
[JsonSerializable(typeof(MailProtectionPatch))]
internal sealed partial class BrokerJson : JsonSerializerContext;
