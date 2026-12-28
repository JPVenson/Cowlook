using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>How a change of an event ended. Nothing is left on the screen of a change that failed.</summary>
/// <param name="Event">What the calendar server has stored. Null if there is no answer to a success, as after a deletion.</param>
/// <param name="Code">A constant of <see cref="ProblemCodes"/>, <see cref="NoAnswer"/>, or null if all went well.</param>
/// <param name="Detail">What the calendar server said, in its own words.</param>
/// <param name="Count">For <c>exceptions-affected</c>: how many occurrences.</param>
/// <param name="Current">For <c>state-mismatch</c>: the event as it is now.</param>
public sealed record EventResult(
    EventDetail? Event = null, string? Code = null, string? Detail = null, int Count = 0, EventDetail? Current = null, IReadOnlyList<FieldError>? Errors = null)
{
    /// <summary>The server could not be reached, or did not answer several times in a row.</summary>
    public const string NoAnswer = "no-answer";

    public bool IsDone => Code is null;
}
