using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

public sealed record MessageBatchRequest([Required] MessageTarget Target, [Required] MessageAction Action);
