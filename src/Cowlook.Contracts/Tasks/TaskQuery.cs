using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Today">The day it is for the person. "My Day" and the groups depend on it.</param>
/// <param name="View">
/// <c>all</c>; <c>myDay</c>: put into My Day for <paramref name="Today"/>; <c>important</c>; <c>planned</c>: has a due date;
/// <c>assigned</c>: somebody else has asked the person to do it.
/// </param>
/// <param name="CalendarIds">Only these lists. Null for all.</param>
/// <param name="Status"><c>open</c>, <c>completed</c>, or <c>any</c> with the open ones first.</param>
/// <param name="Text">Words that all have to be in the title or the notes.</param>
/// <param name="SortBy"><c>order</c> (as arranged by hand, new ones first), <c>due</c>, <c>importance</c>, <c>title</c>, <c>created</c> or <c>myDay</c>.</param>
public sealed record TaskQuery(
    DateOnly Today,
    [AllowedValues("all", "myDay", "important", "planned", "assigned")] string View = "all",
    [IdList(200)] IReadOnlyList<Guid>? CalendarIds = null,
    [AllowedValues("open", "completed", "any")] string Status = "open",
    [StringLength(200)] string? Text = null,
    [AllowedValues("order", "due", "importance", "title", "created", "myDay")] string SortBy = "order",
    bool Descending = false,
    [Range(0, int.MaxValue)] int Position = 0,
    [Range(1, 500)] int Limit = 200);
