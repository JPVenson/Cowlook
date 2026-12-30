using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Which events the calendar shows (specs/ui-05, section 4.4). It is an aid for looking and no setting, so it ends with the session.</summary>
/// <param name="Kind"><c>all</c>, <c>appointments</c> without other people, <c>meetings</c>, or <c>unanswered</c> invitations.</param>
/// <param name="ShowAs"><c>all</c>, <c>busy</c> for everything that takes time, or <c>free</c>.</param>
/// <param name="Repetition"><c>all</c>, <c>single</c> or <c>series</c>.</param>
/// <param name="Category">Its name, or null for every event.</param>
public sealed record EventFilter(string Kind = "all", string ShowAs = "all", string Repetition = "all", string? Category = null)
{
    public static readonly IReadOnlyList<string> Kinds = ["all", "appointments", "meetings", "unanswered"];
    public static readonly IReadOnlyList<string> ShowsAs = ["all", "busy", "free"];
    public static readonly IReadOnlyList<string> Repetitions = ["all", "single", "series"];

    public bool IsOn => this != new EventFilter();

    public bool Matches(EventSummary summary) => Kind switch
    {
        "appointments" => !summary.HasAttendees,
        "meetings" => summary.HasAttendees,
        "unanswered" => summary is { CanRespond: true, MyResponse: "needsAction" },
        _ => true
    } && ShowAs switch
    {
        "busy" => summary.ShowAs != "free",
        "free" => summary.ShowAs == "free",
        _ => true
    } && Repetition switch
    {
        "single" => !summary.IsRecurring,
        "series" => summary.IsRecurring,
        _ => true
    } && (Category is null || summary.Categories.Contains(Category, StringComparer.OrdinalIgnoreCase));
}
