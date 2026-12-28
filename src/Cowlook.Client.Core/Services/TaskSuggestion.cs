using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>A task that could be for today.</summary>
/// <param name="Reason"><c>overdue</c>, <c>today</c> or <c>recent</c>.</param>
public sealed record TaskSuggestion(TaskSummary Task, string Reason);
