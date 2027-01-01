using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace Cowlook.Contracts;

/// <param name="Version">As in <see cref="SogoImport.Version"/>.</param>
/// <param name="TakesFilters">Makes rules, an automatic reply and a forwarding of SOGo's, and switches its filters off.</param>
/// <param name="Signatures">The addresses of those that are wanted.</param>
/// <param name="Settings">The same as for the preview.</param>
public sealed record SogoImportRequest([StringLength(200, MinimumLength = 1)] string Version, bool TakesFilters, [Required, MaxItems(50), NoNulls] IReadOnlyList<string> Signatures, JsonElement? Settings = null, [StringLength(64)] string? Zone = null);
