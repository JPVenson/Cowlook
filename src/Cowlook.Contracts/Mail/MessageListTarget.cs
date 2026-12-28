using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Everything a list shows, however long it is. The members mean the same as in <see cref="MessageQuery"/>.</summary>
/// <param name="CollapseThreads">Each conversation of the list with all its messages in these folders.</param>
/// <param name="Except">Ids of rows that are left out.</param>
public sealed record MessageListTarget(
    [Required] MessageScope Scope, MessageFilter? Filter = null, bool CollapseThreads = false, [IdList(1000)] IReadOnlyList<Guid>? Except = null);
