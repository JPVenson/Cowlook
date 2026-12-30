using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Broker;

namespace Cowlook.Server.Services.Development;

/// <summary>Stands in for the broker where no mailcow is: every password is in order, and nobody takes one away.</summary>
internal sealed class DevelopmentBroker(TimeProvider clock) : IBroker
{
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<int, QuarantinedMessage>> _heldBack = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, TemporaryAddress>> _addresses = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, MailProtection> _protection = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<int, (MailFetch Item, string Password)>> _fetches = new(StringComparer.Ordinal);

    public Task<BrokerSignIn> SignInAsync(string code, IReadOnlyCollection<string> held, CancellationToken cancellationToken) =>
        throw new SignInRefusedException(SignInReasons.ConfigurationError);

    public Task<GrantSync> SyncAsync(IReadOnlyCollection<string> held, CancellationToken cancellationToken) => Task.FromResult(new GrantSync([], "ok"));

    public Task<GrantCheck> CheckAsync(string grantId, CancellationToken cancellationToken) => Task.FromResult(new GrantCheck(true, null));

    /// <summary>As in deploy/dev/postfix: everybody may send as themselves, and wildcard@ as anybody.</summary>
    public Task<MailboxDetails> GetMailboxAsync(string grantId, CancellationToken cancellationToken)
    {
        var address = grantId["development-".Length..];
        var domain = address[(address.LastIndexOf('@') + 1)..];
        return Task.FromResult(new MailboxDetails(null, [domain], address.StartsWith("wildcard@", StringComparison.Ordinal)
            ? [new(address, "ownAddress"), new($"*@{domain}", "catchAll"), new("*", "acl")]
            : [new(address, "ownAddress")]));
    }

    public Task<IReadOnlyList<QuarantinedMessage>> ListQuarantineAsync(string grantId, CancellationToken cancellationToken)
    {
        // Whoever has cleaned up finds something to try it with the next time.
        if (HeldBackFor(grantId).IsEmpty)
        {
            _heldBack.TryRemove(grantId, out _);
        }

        return Task.FromResult<IReadOnlyList<QuarantinedMessage>>([.. HeldBackFor(grantId).Values.OrderByDescending(message => message.HeldAt)]);
    }

    public Task<QuarantinedContent?> ReadQuarantinedAsync(string grantId, int id, CancellationToken cancellationToken) => Task.FromResult(HeldBackFor(grantId).TryGetValue(id, out var message)
        ? new QuarantinedContent(message, Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"""
            From: "Your bank" <{message.Sender}>
            To: {grantId["development-".Length..]}
            Subject: {message.Subject}
            Date: {message.HeldAt:R}
            MIME-Version: 1.0
            Content-Type: multipart/mixed; boundary="part"

            --part
            Content-Type: text/html; charset=utf-8

            <p>Dear customer,</p><p><img src="https://tracker.example/picture.png">please confirm your data at <a href="https://www.bank.example.evil.test/login">www.bank.example</a>.</p>
            --part
            Content-Type: application/zip; name="invoice.zip"
            Content-Disposition: attachment; filename="invoice.zip"
            Content-Transfer-Encoding: base64

            UEsFBgAAAAAAAAAAAAAAAAAAAAAAAA==
            --part--

            """).ReplaceLineEndings("\r\n"))) : null);

    /// <summary>Nobody delivers it here. It only leaves the list.</summary>
    public Task<bool> ReleaseQuarantinedAsync(string grantId, int id, CancellationToken cancellationToken) =>
        Task.FromResult(HeldBackFor(grantId).TryGetValue(id, out var message) && !message.HasVirus && HeldBackFor(grantId).TryRemove(id, out _));

    public Task<bool> DeleteQuarantinedAsync(string grantId, int id, CancellationToken cancellationToken) => Task.FromResult(HeldBackFor(grantId).TryRemove(id, out _));

    public Task<IReadOnlyList<TemporaryAddress>> ListTemporaryAddressesAsync(string grantId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<TemporaryAddress>>([.. AddressesOf(grantId).Values.OrderByDescending(address => address.CreatedAt)]);

    /// <summary>Nobody delivers to it here.</summary>
    public async Task<IReadOnlyList<TemporaryAddress>?> AddTemporaryAddressAsync(string grantId, TemporaryAddressTerm term, CancellationToken cancellationToken)
    {
        var address = $"{Guid.NewGuid().ToString("N")[..6]}.{Guid.NewGuid().ToString("N")[..5]}@{grantId[(grantId.LastIndexOf('@') + 1)..]}";
        AddressesOf(grantId)[address] = new(address, term.Description, clock.GetUtcNow(), EndOf(term));
        return await ListTemporaryAddressesAsync(grantId, cancellationToken);
    }

    public Task<bool> ChangeTemporaryAddressAsync(string grantId, string address, TemporaryAddressTerm term, CancellationToken cancellationToken)
    {
        var isKnown = AddressesOf(grantId).TryGetValue(address, out var known);
        if (isKnown)
        {
            AddressesOf(grantId)[address] = known! with { EndsAt = EndOf(term) };
        }

        return Task.FromResult(isKnown);
    }

    public Task<bool> DeleteTemporaryAddressAsync(string grantId, string address, CancellationToken cancellationToken) => Task.FromResult(AddressesOf(grantId).TryRemove(address, out _));

    public Task<IReadOnlyList<BookableRoom>> ListRoomsAsync(string grantId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<BookableRoom>>([new("projector@example.test", "Projector", "resource"), new("room1@example.test", "Room 1", "room")]);

    /// <summary>What was new when somebody looked is done the next time. The password "wrong" is wrong.</summary>
    public Task<MailFetchList> ListFetchesAsync(string grantId, CancellationToken cancellationToken)
    {
        var known = FetchesOf(grantId);
        MailFetch[] now = [.. known.Values.OrderBy(fetch => fetch.Item.Id).Select(fetch => fetch.Item)];
        foreach (var (item, password) in known.Values.Where(fetch => fetch.Item is { State: "waiting", IsActive: true }).ToArray())
        {
            known[item.Id] = (item with { State = password == "wrong" ? "credentials" : "done" }, password);
        }

        return Task.FromResult(new MailFetchList([new(1, "Old provider", "imap.old.example"), new(2, "University", null)], now));
    }

    public Task<bool> AddFetchAsync(string grantId, MailFetchRequest request, CancellationToken cancellationToken)
    {
        var known = FetchesOf(grantId);
        var source = request.SourceId == 1 ? "Old provider" : "University";
        var id = known.Keys.DefaultIfEmpty().Max() + 1;
        return Task.FromResult(!known.Values.Any(fetch => (fetch.Item.SourceName, fetch.Item.UserName) == (source, request.UserName))
            && known.TryAdd(id, (new(id, source, request.UserName, "waiting", request.IntervalMinutes, request.MaxAgeDays, request.Folder, IsActive: true), request.Password)));
    }

    public Task<bool> ChangeFetchAsync(string grantId, int id, MailFetchPatch patch, CancellationToken cancellationToken)
    {
        var isKnown = FetchesOf(grantId).TryGetValue(id, out var fetch);
        if (isKnown)
        {
            FetchesOf(grantId)[id] = (fetch.Item with { IsActive = patch.IsActive ?? fetch.Item.IsActive, State = patch.Password is null ? fetch.Item.State : "waiting" }, patch.Password ?? fetch.Password);
        }

        return Task.FromResult(isKnown);
    }

    public Task<bool> DeleteFetchAsync(string grantId, int id, CancellationToken cancellationToken) => Task.FromResult(FetchesOf(grantId).TryRemove(id, out _));

    private ConcurrentDictionary<int, (MailFetch Item, string Password)> FetchesOf(string grantId) => _fetches.GetOrAdd(grantId, _ => new());

    public Task<MailProtection?> FindProtectionAsync(string grantId, CancellationToken cancellationToken) => Task.FromResult<MailProtection?>(ProtectionOf(grantId));

    /// <summary>The filter is not here, so nothing changes but what is said about it.</summary>
    public Task<bool> ChangeProtectionAsync(string grantId, MailProtectionPatch patch, CancellationToken cancellationToken)
    {
        var now = ProtectionOf(grantId);
        if (patch.Sender is { } listing)
        {
            var pattern = listing.Pattern.Contains('@', StringComparison.Ordinal) ? listing.Pattern : $"*@{listing.Pattern}";
            if (!pattern.Contains('.', StringComparison.Ordinal) || pattern.Contains(' ', StringComparison.Ordinal))
            {
                return Task.FromResult(false);
            }

            now = now with { Senders = [.. now.Senders.Where(sender => sender.IsForDomain || sender.Pattern != pattern), .. listing.IsTrusted is { } isTrusted ? new[] { new FilteredSender(pattern, isTrusted) } : []] };
        }

        _protection[grantId] = now with
        {
            Strictness = patch.Strictness ?? now.Strictness,
            JunkScore = (patch.Strictness ?? now.Strictness) switch { JunkStrictness.Strict => 4.8, JunkStrictness.Lenient => 12.8, _ => 8 },
            HeldBackMail = patch.HeldBackMail ?? now.HeldBackMail,
            HeldBackKinds = patch.HeldBackKinds ?? now.HeldBackKinds,
            EncryptedArrival = patch.EncryptedArrival ?? now.EncryptedArrival,
            EncryptedSending = patch.EncryptedSending ?? now.EncryptedSending
        };
        return Task.FromResult(true);
    }

    private MailProtection ProtectionOf(string grantId) =>
        _protection.GetOrAdd(grantId, _ => new(JunkStrictness.Usual, 8, 15, [new("*@partner.example", IsTrusted: true, IsForDomain: true)], "hourly", "refused", EncryptedArrival: false, EncryptedSending: false));

    private DateTimeOffset? EndOf(TemporaryAddressTerm term) => term.Days is { } days ? clock.GetUtcNow().AddDays(days) : null;

    private ConcurrentDictionary<string, TemporaryAddress> AddressesOf(string grantId) => _addresses.GetOrAdd(grantId, _ => new(StringComparer.OrdinalIgnoreCase));

    public Task ReleaseAsync(string grantId, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>One of each kind, for whoever asks first since the start.</summary>
    private ConcurrentDictionary<int, QuarantinedMessage> HeldBackFor(string grantId) => _heldBack.GetOrAdd(grantId, _ =>
    {
        var now = clock.GetUtcNow();
        return new(new[]
        {
            new QuarantinedMessage(1, "security@bank.example", "Your account needs attention", now.AddHours(-2), 18.4, IsRejected: true, HasVirus: false),
            new QuarantinedMessage(2, "scanner@office.example", "Scanned document", now.AddHours(-9), 25, IsRejected: true, HasVirus: true),
            new QuarantinedMessage(3, null, null, now.AddDays(-3), 9.1, IsRejected: false, HasVirus: false)
        }.ToDictionary(message => message.Id));
    });
}
