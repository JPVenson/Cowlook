using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

public sealed record ReminderDismissRequest([Required, ItemCount(200, 1)] IReadOnlyList<string> ReminderIds);
