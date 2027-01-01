using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace Cowlook.Contracts;

/// <param name="Settings">
/// Of the settings of SOGo the entries <c>SOGoSieveFilters</c>, <c>Vacation</c>, <c>Forward</c>, <c>SOGoMailIdentities</c>, <c>SOGoTimeZone</c>,
/// <c>SOGoMailUseSignatureOnNew</c> and <c>SOGoMailUseSignatureOnReply</c>. Null asks SOGo, which answers only if the operator lets it.
/// </param>
/// <param name="Zone">The IANA id of the time zone of the person, in which the days of an automatic reply begin.</param>
public sealed record SogoImportPreviewRequest(JsonElement? Settings = null, [StringLength(64)] string? Zone = null)
{
    /// <summary>Pictures in signatures are part of the settings.</summary>
    public const int MaxBytes = 6 * 1024 * 1024;
}
