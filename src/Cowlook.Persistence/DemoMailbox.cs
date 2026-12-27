using Cowlook.Contracts;
using System.Security.Cryptography;

namespace Cowlook.Persistence;

// A bounded set of fictional plain-text fixtures. Only the Development route can read them.
// Each account gets an independent mutable copy, so a demo action cannot leak across accounts.
public sealed class DemoMailbox(TimeProvider clock)
{
    private sealed record Letter(
        string Role,
        string Sender,
        string Address,
        string Subject,
        string Text,
        int MinutesAgo,
        bool Unread = false,
        bool Flagged = false);

    private sealed record Message(
        Guid Id,
        string Role,
        string Sender,
        string Address,
        string Subject,
        string Text,
        DateTimeOffset ReceivedAt,
        bool Unread,
        bool Flagged,
        bool Pinned,
        string ConversationId);

    private sealed record UndoSnapshot(Guid Id, string Role, bool Unread, bool Flagged, bool Pinned);
    private sealed record UndoEntry(Guid AccountId, DateTimeOffset CreatedAt, IReadOnlyList<UndoSnapshot> Items);

    private static readonly Letter[] Letters =
    [
        new("inbox", "Nora Fischer", "nora@atelier.example", "A first look at the summer exhibition",
            "The prints arrived this morning, and the colours came out beautifully. I set aside the large window for the coastal series.\n\nCould you stop by the studio on Thursday at 10? We can try the two layouts while the light is good.\n\nSee you there,\nNora", 8, true, true),
        new("inbox", "Leo Ortiz", "leo@trails.example", "Saturday’s route along the river",
            "Meet by the footbridge at nine. The café at the halfway point is open again, so we can stop for breakfast on the way back.\n\nI’ll bring the maps.\nLeo", 37, true),
        new("inbox", "Studio North", "team@north.example", "Weekly design review",
            "We have twenty minutes for the new colour studies and another ten for questions. Please bring one print from each series.\n\nThanks for getting the proofs ready so quickly.", 82),
        new("inbox", "Jules Martin", "jules@garden.example", "Seeds for the community garden",
            "We have basil and three types of mint left to plant. Would you like some for the courtyard?\n\nJules", 114, false, true),
        new("inbox", "Mira Chen", "mira@paper.example", "Re: Paper samples",
            "Yes, the warm white stock is available in both sizes. I can drop off a sample pack tomorrow afternoon.\n\nBest,\nMira", 190, true),
        new("inbox", "The Reading Room", "hello@reading.example", "Your books are ready to collect",
            "Your two reservations are on the first shelf by the desk. We will hold them for seven days.\n\nSee you soon!", 355),
        new("inbox", "Alex Morgan", "alex@atlas.example", "Notes from our planning session",
            "I made a short list of the places we discussed. The station is a good starting point, and the market hall is just a short walk away.", 1460),
        new("inbox", "Tess Bell", "tess@makers.example", "Workshop places confirmed",
            "We have a table for four at the bookbinding workshop. All materials are provided and the doors open at six.", 1720, true),
        new("inbox", "River Cinema", "tickets@river.example", "Outdoor screenings this week",
            "The courtyard is open for evening screenings again. Bring a blanket and arrive before sunset.", 2030),
        new("inbox", "Eli Wang", "eli@coffee.example", "Catch up next week?",
            "I’ll be near the library on Tuesday. Let’s meet at the little coffee shop across the street if you’re free.", 3180),
        new("sent", "Development user", "development@example.test", "Re: Weekly design review",
            "I can bring both sets of prints to the review. See you at the studio!", 260),
        new("archive", "Nora Fischer", "nora@atelier.example", "Studio hours",
            "We’re open until seven on weekdays and five on Saturday.", 8800),
        new("inbox", "Priya Nair", "priya@maple.example", "A small change to the schedule",
            "The Wednesday walk starts half an hour earlier. The path is shaded in the morning, so it should be comfortable.", 230, true),
        new("inbox", "Owen Brooks", "owen@harbour.example", "Keys for the rehearsal room",
            "I left the spare keys in the blue envelope at reception. Please return them after the evening session.", 490),
        new("inbox", "Marisol Vega", "marisol@citrus.example", "Recipe notes for Sunday",
            "The lemon cake works best when the zest is rubbed into the sugar first. I wrote the steps on the card.", 720, true),
        new("inbox", "Cedar Street Library", "notices@cedar.example", "A new shelf in local history",
            "The local history collection has moved beside the reading tables. We added a shelf of maps from the old railway.", 1120),
        new("inbox", "Theo Grant", "theo@fieldnote.example", "Photographs from the wetlands",
            "I selected eight photographs from yesterday’s walk. The heron stayed near the reeds until sunset.", 1380, false, true),
        new("inbox", "Ada Kim", "ada@lantern.example", "Could you review the short note?",
            "The introduction is nearly done. I would appreciate a second pair of eyes on the last paragraph before Friday.", 1890, true),
        new("inbox", "Northside Bakery", "orders@northside.example", "Your bread order is confirmed",
            "Two rye loaves and one seeded roll will be ready after four. Thank you for ordering ahead.", 2380),
        new("inbox", "Samir Patel", "samir@terrace.example", "Plants for the balcony",
            "The small rosemary plant will tolerate the afternoon sun. I can bring it by after work on Monday.", 2840),
        new("inbox", "Lina Weber", "lina@studio.example", "The blue chair is available",
            "The chair is still available, and I measured the doorway to make sure it will fit. Let me know if you want it held.", 3610, false, true),
        new("inbox", "Harper Cole", "harper@westend.example", "Sunday market details",
            "The market is in the square this weekend. The flower stall will be beside the fountain as usual.", 4320),
        new("inbox", "Milo Chen", "milo@station.example", "Train times for next month",
            "The early train leaves at 07:18 on weekdays. I saved the timetable in the shared folder.", 5100),
        new("inbox", "Green Room Theatre", "boxoffice@greenroom.example", "A quiet matinee next week",
            "There are still seats for the Thursday matinee. The doors open at one and the performance begins at two.", 6220),
        new("sent", "Development user", "development@example.test", "Re: Plants for the balcony",
            "Monday after work sounds good. I’ll clear a place by the window.", 1440),
        new("sent", "Development user", "development@example.test", "Map for the river walk",
            "I marked the footbridge and the café on the map. It is attached here for the group.", 3860),
        new("archive", "Nora Fischer", "nora@atelier.example", "Winter catalogue notes",
            "The catalogue proof has the correct captions now. Thank you for checking every line.", 15000),
        new("archive", "Theo Grant", "theo@fieldnote.example", "A list of quiet trails",
            "These three trails are open in winter and have good views even on cloudy days.", 20400),
        new("junk", "Prize Desk", "offers@unknown.example", "A surprising offer",
            "This fictional fixture represents a message placed in junk for the action demo.", 920, true),
        new("junk", "Daily Alerts", "digest@unknown.example", "Your daily digest",
            "This fictional digest is here to demonstrate the junk folder and unread counts.", 2400),
        new("trash", "Old Workshop", "closed@makers.example", "The old workshop notice",
            "This fictional message is already in the trash folder.", 10800),
        new("trash", "Calendar Robot", "old@calendar.example", "An expired reminder",
            "This fictional reminder is retained in the trash fixture only.", 17300)
    ];

    private readonly object _gate = new();
    private readonly Dictionary<Guid, List<Message>> _mailboxes = [];
    private readonly Dictionary<string, UndoEntry> _undo = new(StringComparer.Ordinal);
    private readonly DateTimeOffset _referenceTime = clock.GetUtcNow();

    public static (int Total, int Unread) Counts(string role)
        => (Letters.Count(m => m.Role == role), Letters.Count(m => m.Role == role && m.Unread));

    public void EnsureAccount(Guid accountId)
    {
        lock (_gate)
        {
            EnsureAccountUnsafe(accountId);
        }
    }

    public (int Total, int Unread) Counts(Guid accountId, string role)
    {
        lock (_gate)
        {
            var rows = EnsureAccountUnsafe(accountId).Where(m => m.Role == role).ToArray();
            return (rows.Length, rows.Count(m => m.Unread));
        }
    }

    public DemoWindow Query(string role, DemoQuery request) => Query(Guid.Empty, role, request);

    public DemoWindow Query(Guid accountId, string role, DemoQuery request)
    {
        lock (_gate)
        {
            var rows = EnsureAccountUnsafe(accountId).Where(m => m.Role == role);
            var search = request.Search.Trim();
            rows = rows
                .Where(m => request.Filter == "all" || (request.Filter == "unread" ? m.Unread : m.Flagged))
                .Where(m => m.Sender.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || m.Address.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || m.Subject.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || m.Text.Contains(search, StringComparison.OrdinalIgnoreCase));
            return new DemoWindow(rows.OrderByDescending(m => m.Pinned)
                .ThenByDescending(m => m.ReceivedAt).Select(ToContract).ToArray());
        }
    }

    public int ApplyAction(Guid accountId, string sourceRole, IReadOnlyList<Guid> ids, string action)
        => ApplyActionWithUndo(accountId, sourceRole, ids, action).Changed;

    public DemoMessageActionResult ApplyActionWithUndo(Guid accountId, string sourceRole,
        IReadOnlyList<Guid> ids, string action)
    {
        lock (_gate)
        {
            PruneUndoUnsafe();
            var rows = EnsureAccountUnsafe(accountId);
            var selected = rows.Where(m => m.Role == sourceRole && ids.Contains(m.Id)).ToArray();
            if (selected.Length == 0)
            {
                return new(0);
            }

            var undoToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            _undo[undoToken] = new(accountId, clock.GetUtcNow(), selected
                .Select(m => new UndoSnapshot(m.Id, m.Role, m.Unread, m.Flagged, m.Pinned)).ToArray());
            foreach (var message in selected)
            {
                var index = rows.IndexOf(message);
                rows[index] = action switch
                {
                    "read" => message with { Unread = false },
                    "unread" => message with { Unread = true },
                    "flag" => message with { Flagged = true },
                    "unflag" => message with { Flagged = false },
                    "pin" => message with { Pinned = true },
                    "unpin" => message with { Pinned = false },
                    "archive" => message with { Role = "archive" },
                    "trash" => message with { Role = "trash" },
                    "junk" => message with { Role = "junk" },
                    "inbox" => message with { Role = "inbox" },
                    _ => message
                };
            }
            return new(selected.Length, undoToken);
        }
    }

    public int UndoAction(Guid accountId, string undoToken)
    {
        lock (_gate)
        {
            PruneUndoUnsafe();
            if (!_undo.Remove(undoToken, out var entry) || entry.AccountId != accountId)
            {
                return 0;
            }

            var rows = EnsureAccountUnsafe(accountId);
            var changed = 0;
            foreach (var snapshot in entry.Items)
            {
                var index = rows.FindIndex(message => message.Id == snapshot.Id);
                if (index < 0)
                {
                    continue;
                }

                rows[index] = rows[index] with
                {
                    Role = snapshot.Role,
                    Unread = snapshot.Unread,
                    Flagged = snapshot.Flagged,
                    Pinned = snapshot.Pinned
                };
                changed++;
            }
            return changed;
        }
    }

    private void PruneUndoUnsafe()
    {
        var cutoff = clock.GetUtcNow() - TimeSpan.FromMinutes(10);
        foreach (var token in _undo.Where(pair => pair.Value.CreatedAt < cutoff).Select(pair => pair.Key).ToArray())
        {
            _undo.Remove(token);
        }
    }

    private List<Message> EnsureAccountUnsafe(Guid accountId)
    {
        if (_mailboxes.TryGetValue(accountId, out var rows))
        {
            return rows;
        }

        rows = Letters.Select(letter => new Message(Guid.CreateVersion7(), letter.Role, letter.Sender,
            letter.Address, letter.Subject, letter.Text, _referenceTime.AddMinutes(-letter.MinutesAgo),
            letter.Unread, letter.Flagged, false, ConversationIdFor(letter.Subject))).ToList();
        _mailboxes.Add(accountId, rows);
        return rows;
    }

    private static DemoMessage ToContract(Message message)
        => new(message.Id, message.Sender, message.Address, message.Subject,
            message.Text.Split('\n', 2)[0], message.ReceivedAt, message.Unread, message.Flagged, message.Text,
            message.Pinned, message.ConversationId);

    private static string ConversationIdFor(string subject)
    {
        var value = subject.Trim();
        while (value.StartsWith("re:", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("fw:", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("fwd:", StringComparison.OrdinalIgnoreCase))
        {
            var separator = value.IndexOf(':');
            value = separator < 0 ? value : value[(separator + 1)..].TrimStart();
        }

        return value.ToUpperInvariant();
    }
}
