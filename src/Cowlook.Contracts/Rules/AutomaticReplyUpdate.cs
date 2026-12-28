using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <inheritdoc cref="AutomaticReplyDocument"/>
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
    bool? IncludePrevious = null);
