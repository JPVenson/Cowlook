using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>What a browser says about itself after somebody has agreed to notices.</summary>
/// <param name="Endpoint">The address its push service has given it.</param>
/// <param name="Key">Its public key, in base64url.</param>
/// <param name="Secret">Its secret, in base64url.</param>
/// <param name="Zone">IANA id of the time zone in which notices write times.</param>
/// <param name="Language">Language of the notices.</param>
/// <param name="ShowsDetails">Whether they name sender and subject.</param>
public sealed record NoticeTargetRequest(
    [Required, StringLength(2048)] string Endpoint,
    [Required, StringLength(128)] string Key,
    [Required, StringLength(64)] string Secret,
    [Required, StringLength(64)] string Zone,
    [Required, RegularExpression("en|de")] string Language,
    bool ShowsDetails);
