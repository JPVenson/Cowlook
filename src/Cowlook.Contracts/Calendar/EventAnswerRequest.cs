using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="OccurrenceKey">Answers for one occurrence only. Null answers for the event or the whole series.</param>
public sealed record EventAnswerRequest(
    [Required, AllowedValues("accepted", "tentative", "declined")] string Response,
    [Required, StringLength(64)] string Zone,
    [StringLength(20)] string? OccurrenceKey = null);
