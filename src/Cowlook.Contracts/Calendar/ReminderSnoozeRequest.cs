using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <param name="Minutes">From now on.</param>
public sealed record ReminderSnoozeRequest([Required, ItemCount(200, 1)] IReadOnlyList<string> ReminderIds, [Range(1, 43_200)] int Minutes);
