using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Response"><c>delegated</c> has <paramref name="DelegateTo"/> go instead.</param>
/// <param name="DelegateTo">Only with that answer, and only where the calendar server tells everybody about it.</param>
/// <param name="OccurrenceKey">Answers for one occurrence only. Null answers for the event or the whole series.</param>
public sealed record EventAnswerRequest(
    [Required, AllowedValues("accepted", "tentative", "declined", "delegated")] string Response,
    [Required, StringLength(64)] string Zone,
    [StringLength(20)] string? OccurrenceKey = null,
    AttendeeDraft? DelegateTo = null);
