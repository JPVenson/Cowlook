using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>A small step on the way to a task.</summary>
public sealed record TaskStep([Required, DisplayText(255)] string Title, bool IsCompleted = false);
