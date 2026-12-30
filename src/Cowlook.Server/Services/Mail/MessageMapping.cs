using Cowlook.Contracts;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Mail;

internal static class MessageMapping
{
    public static MessageSummary ToSummary(this MessageDto message) => new(
        message.Id.Value, message.AccountId.Value, message.FolderId.Value, message.ThreadId.Value,
        message.InvitationMethod switch { null => "mail", "REQUEST" => "invitation", "CANCEL" => "cancellation", "REPLY" => "response", _ => "other" },
        message.Subject, message.From?.ToAddress(), message.To.ToAddresses(), message.ToCount, message.ReceivedAt, message.SentAt, message.Size,
        message.Preview, IsUnread: !message.IsSeen, message.IsFlagged, message.IsPinned, message.IsAnswered, message.IsForwarded, message.IsDraft,
        ToImportance(message.Importance), message.HasAttachments, message.InvitationMethod is not null,
        [.. message.Keywords.Where(keyword => !keyword.StartsWith('$') || keyword.StartsWith("$label", StringComparison.Ordinal))],
        message.Files is { Count: > 0 } files ? files : null);

    public static MailAddress ToAddress(this RemoteAddress address) => new(address.Name, address.Address);

    public static IReadOnlyList<MailAddress> ToAddresses(this IEnumerable<RemoteAddress> addresses) => [.. addresses.Select(ToAddress)];

    public static string ToImportance(int importance) => importance switch { > 0 => "high", < 0 => "low", _ => "normal" };
}
