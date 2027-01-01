using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <inheritdoc cref="AutomaticReplyDocument"/>
/// <param name="Html">Takes the place of <paramref name="Text"/>, which is then made from it. It is cleaned, and pictures are taken out.</param>
/// <param name="ExternalHtml">Takes the place of <paramref name="ExternalText"/> in the same way.</param>
/// <param name="IncludePrevious">
/// False switches the previous filters off in the same step, for the case that they answer as well.
/// </param>
public sealed record AutomaticReplyUpdate(
    [AllowedValues("disabled", "alwaysEnabled", "scheduled")] string Mode,
    DateTimeOffset? Start = null,
    DateTimeOffset? End = null,
    string? Subject = null,
    string? Text = null,
    [AllowedValues("all", "none")] string ExternalAudience = "all",
    string? ExternalText = null,
    int ReplyIntervalDays = 7,
    bool? IncludePrevious = null,
    string? Html = null,
    string? ExternalHtml = null);
