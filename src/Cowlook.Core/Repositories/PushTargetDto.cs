using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>A browser that wants to be told about mail and reminders while no tab is open. It ends with its session.</summary>
/// <param name="Endpoint">Where the maker of the browser takes messages for it.</param>
/// <param name="Key">The public key of the browser, an uncompressed point on P-256.</param>
/// <param name="Secret">What only the browser and cowlook know. Without it the maker of the browser cannot read along.</param>
/// <param name="Zone">In which times are written.</param>
/// <param name="Language">Two letters.</param>
/// <param name="ShowsDetails">Whether a notice names sender and subject, which stand on a locked screen then.</param>
public sealed record PushTargetDto(SessionId SessionId, PrincipalId PrincipalId, string Endpoint, byte[] Key, byte[] Secret, string Zone, string Language, bool ShowsDetails);
