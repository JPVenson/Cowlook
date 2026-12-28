using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What was typed and chosen in the line for a new task. The view it is added in fills in the rest.</summary>
/// <param name="ListId">Null for the open list, or the default one in a view over all lists.</param>
/// <param name="RemindAt">Wall-clock time of this device.</param>
/// <param name="IsForPlace">False for a task that is made elsewhere, for example from a message. It goes to the default list as it is.</param>
public sealed record NewTask(
    string Title, Guid? ListId = null, DateOnly? Due = null, DateTime? RemindAt = null, Recurrence? Recurrence = null, string? Notes = null, bool IsForPlace = true);
