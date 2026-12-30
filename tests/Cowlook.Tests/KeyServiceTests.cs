using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class KeyServiceTests : IDisposable
{
    private static readonly KeyInfo Key = new(Guid.CreateVersion7(), "openpgp", "0123ABCD", "Ann", ["ann@example.org"], "Ed25519", null, DateTimeOffset.UnixEpoch, null, true, false, false, true, true, []);
    private readonly FakeKeyRepository _repository = new();
    private readonly ClientSession _session = new(new ClientServiceTests.FakeNavigator());
    private readonly KeyService _keys;

    public KeyServiceTests()
    {
        _keys = new(_repository, new ReadingService(new ClientServiceTests.FakeMailRepository(), _session), _session);
        _session.Begin(Guid.CreateVersion7());
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public async Task An_unlocked_key_is_known_until_the_session_ends()
    {
        await _keys.LoadAsync();
        Assert.False(Assert.Single(_keys.Items).IsUnlocked);
        Assert.True(await _keys.UnlockAsync(Key.Id, "right"));
        Assert.True(Assert.Single(_keys.Items).IsUnlocked);
        _session.EndIfRefused(new ApiException(HttpStatusCode.Unauthorized, null));
        Assert.Empty(_keys.Items);
    }

    [Fact]
    public async Task A_wrong_passphrase_changes_nothing_and_is_named()
    {
        await _keys.LoadAsync();
        var changes = 0;
        _keys.Changed += () => changes++;
        Assert.False(await _keys.UnlockAsync(Key.Id, "wrong"));
        Assert.Equal((ProblemCodes.PassphraseWrong, 1, false), (_keys.Problem, changes, _keys.Items[0].IsUnlocked));
        Assert.Null(await _keys.ExportAsync(Key.Id, "wrong"));
        Assert.Equal("ann.asc", (await _keys.ExportAsync(Key.Id, "right"))!.Name);
        Assert.Null(_keys.Problem);
    }

    [Fact]
    public async Task The_real_subject_is_known_from_opening_the_message_until_the_keys_are_locked()
    {
        var repository = new ClientServiceTests.FakeMailRepository
        {
            Body = _ => new(null!, new("ok", false, false, 0, false, 0, [], false, false, false, Protection: new("openpgp", "opened", [], [], "Plans")), "", "", [])
        };
        var reading = new ReadingService(repository, _session);
        var message = new MessageSummary(Guid.CreateVersion7(), Guid.Empty, Guid.Empty, Guid.Empty, "mail", "[...]", null, [], 0, DateTimeOffset.UnixEpoch, null, 1, "", false, false, false, false, false, false, "normal",
            false, false, []);
        Assert.Equal("[...]", reading.SubjectOf(message));
        await reading.ReloadBodyAsync(message.Id);
        Assert.Equal("Plans", reading.SubjectOf(message));
        reading.ForgetProtected();
        Assert.Equal("[...]", reading.SubjectOf(message));
        await reading.ReloadBodyAsync(message.Id);
        _session.EndIfRefused(new ApiException(HttpStatusCode.Unauthorized, null));
        Assert.Equal("[...]", reading.SubjectOf(message));
    }

    private sealed class FakeKeyRepository : IKeyRepository
    {
        private bool _isUnlocked;

        public Task<KeyList> ListAsync(CancellationToken cancellationToken) => Task.FromResult(new KeyList([Key with { IsUnlocked = _isUnlocked }]));

        public Task<KeyList> UnlockAsync(Guid id, string passphrase, CancellationToken cancellationToken)
        {
            Check(passphrase);
            _isUnlocked = true;
            return ListAsync(cancellationToken);
        }

        public Task<KeyFile> ExportAsync(Guid id, string passphrase, CancellationToken cancellationToken)
        {
            Check(passphrase);
            return Task.FromResult(new KeyFile("ann.asc", [1]));
        }

        public Task<KeyList> ImportAsync(KeyImportRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<KeyList> CreateAsync(KeyCreateRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<KeyList> LockAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<KeyList> UpdateAsync(Guid id, KeyPatch patch, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<KeyList> DeleteAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<KeyFile> ExportPublicAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<KeyCheck> CheckAsync(KeyCheckRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<KeyList> AddFromMessageAsync(Guid messageId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<KeyList> LookUpAsync(string address, CancellationToken cancellationToken) => throw new NotSupportedException();

        private static void Check(string passphrase)
        {
            if (passphrase != "right")
            {
                throw new ApiException(HttpStatusCode.UnprocessableEntity, new Problem("", "", 422, ProblemCodes.PassphraseWrong, ""));
            }
        }
    }
}
