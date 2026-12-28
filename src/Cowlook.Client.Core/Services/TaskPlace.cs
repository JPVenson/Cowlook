using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What the list of tasks shows: one of the views over all lists, or one list.</summary>
/// <param name="View"><c>myDay</c>, <c>important</c>, <c>planned</c>, <c>assigned</c> or <c>all</c>.</param>
/// <param name="ListId">For one list, with the view <c>all</c>.</param>
public sealed record TaskPlace(string View, Guid? ListId = null)
{
    public static readonly TaskPlace MyDay = new("myDay");
    public static readonly TaskPlace Important = new("important");
    public static readonly TaskPlace Planned = new("planned");
    public static readonly TaskPlace Assigned = new("assigned");
    public static readonly TaskPlace All = new("all");

    public static TaskPlace List(Guid id) => new("all", id);

    /// <summary>Whether a task belongs here. The server decides in the same way (<c>TaskService.IsIn</c>).</summary>
    public bool Contains(TaskSummary task, DateOnly today) => View switch
    {
        "myDay" => task.MyDay == today,
        "important" => task.Importance == "high",
        "planned" => task.Due is not null,
        "assigned" => task.AssignedBy is not null,
        _ => ListId is null || task.CalendarId == ListId
    };
}
