using System.Security.Cryptography;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Persistence.Development;

/// <summary>Keeps one independent copy of the fictional messages per account, until the process ends.</summary>
internal sealed class DevelopmentMailboxRepository(TimeProvider clock) : IDevelopmentMailboxRepository
{
    private static readonly TimeSpan UndoLifetime = TimeSpan.FromMinutes(10);

    private readonly Lock _gate = new();
    private readonly Dictionary<AccountId, List<DevelopmentMessageDto>> _mailboxes = [];
    private readonly Dictionary<string, UndoEntry> _undo = new(StringComparer.Ordinal);
    private readonly DateTimeOffset _startedAt = clock.GetUtcNow();

    public FolderCountsDto Count(AccountId accountId, string role)
    {
        lock (_gate)
        {
            var messages = Open(accountId).Where(message => message.Role == role).ToArray();
            return new(messages.Length, messages.Count(message => message.IsUnread));
        }
    }

    public IReadOnlyList<DevelopmentMessageDto> Query(AccountId accountId, string role, string search, string filter)
    {
        var text = search.Trim();
        lock (_gate)
        {
            return Open(accountId)
                .Where(message => message.Role == role)
                .Where(message => filter switch
                {
                    "unread" => message.IsUnread,
                    "flagged" => message.IsFlagged,
                    _ => true
                })
                .Where(message => Contains(message.Sender) || Contains(message.Address)
                    || Contains(message.Subject) || Contains(message.Text))
                .OrderByDescending(message => message.IsPinned).ThenByDescending(message => message.ReceivedAt)
                .ToArray();
        }

        bool Contains(string value) => value.Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    public DevelopmentActionDto Apply(AccountId accountId, string role, IReadOnlyCollection<Guid> messageIds, string action)
    {
        lock (_gate)
        {
            ForgetExpiredUndo();
            var messages = Open(accountId);
            var before = messages.Where(message => message.Role == role && messageIds.Contains(message.Id)).ToArray();
            if (before.Length == 0)
            {
                return new(0, null);
            }

            foreach (var message in before)
            {
                messages[messages.IndexOf(message)] = Change(message, action);
            }

            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            _undo.Add(token, new(accountId, clock.GetUtcNow(), before));
            return new(before.Length, token);
        }
    }

    public int Undo(AccountId accountId, string undoToken)
    {
        lock (_gate)
        {
            ForgetExpiredUndo();

            // Compare the owner first. Another account must not even be able to use up the token.
            if (!_undo.TryGetValue(undoToken, out var entry) || entry.AccountId != accountId)
            {
                return 0;
            }

            _undo.Remove(undoToken);
            var messages = Open(accountId);
            foreach (var message in entry.Before)
            {
                messages[messages.FindIndex(candidate => candidate.Id == message.Id)] = message;
            }

            return entry.Before.Count;
        }
    }

    private static DevelopmentMessageDto Change(DevelopmentMessageDto message, string action) => action switch
    {
        "read" => message with { IsUnread = false },
        "unread" => message with { IsUnread = true },
        "flag" => message with { IsFlagged = true },
        "unflag" => message with { IsFlagged = false },
        "pin" => message with { IsPinned = true },
        "unpin" => message with { IsPinned = false },
        "archive" or "trash" or "junk" or "inbox" => message with { Role = action },
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown action.")
    };

    private List<DevelopmentMessageDto> Open(AccountId accountId)
    {
        if (!_mailboxes.TryGetValue(accountId, out var messages))
        {
            messages = DevelopmentLetters.All.Select(letter => new DevelopmentMessageDto(
                Guid.CreateVersion7(), letter.Role, letter.Sender, letter.Address, letter.Subject, letter.Text,
                _startedAt.AddMinutes(-letter.MinutesAgo), letter.Unread, letter.Flagged, IsPinned: false,
                ConversationIdFor(letter.Subject))).ToList();
            _mailboxes.Add(accountId, messages);
        }

        return messages;
    }

    private void ForgetExpiredUndo()
    {
        var oldest = clock.GetUtcNow() - UndoLifetime;
        foreach (var (token, _) in _undo.Where(pair => pair.Value.CreatedAt < oldest).ToArray())
        {
            _undo.Remove(token);
        }
    }

    /// <summary>The subject without its reply and forward prefixes.</summary>
    private static string ConversationIdFor(string subject)
    {
        string[] prefixes = ["re:", "fw:", "fwd:"];
        var value = subject.Trim();
        while (prefixes.FirstOrDefault(prefix => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) is { } found)
        {
            value = value[found.Length..].TrimStart();
        }

        return value.ToUpperInvariant();
    }

    private sealed record UndoEntry(AccountId AccountId, DateTimeOffset CreatedAt, IReadOnlyList<DevelopmentMessageDto> Before);
}
