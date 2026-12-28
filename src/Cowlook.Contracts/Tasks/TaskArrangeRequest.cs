using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Gives tasks their places in the order by hand, all of them or none. Tasks that are gone meanwhile are passed over.</summary>
public sealed record TaskArrangeRequest([Required, ItemCount(TaskArrangeRequest.Most, 1)] IReadOnlyList<TaskPlacement> Tasks)
{
    public const int Most = 500;
}
