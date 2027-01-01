using Cowlook.Client.Core.Repositories;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Changes of settings that come faster than the server answers.</summary>
public sealed class SettingsServiceTests : IDisposable
{
    private readonly SlowSettingsRepository _repository = new();
    private readonly ClientSession _session = new(new FakeTab());
    private readonly SettingsService _settings;

    public SettingsServiceTests()
    {
        _settings = new(_repository, _session);
        _settings.Show(_repository.Stored);
    }

    public void Dispose() => _session.Dispose();

    [Fact]
    public async Task An_answer_does_not_hide_what_was_changed_after_the_question()
    {
        var first = _settings.SetActionsAsync(new(Row: ["read"]));
        var second = _settings.SetActionsAsync(new(Row: [.. _settings.Actions.Row, "flag"]));
        var third = _settings.SetThemeAsync("dark");
        _repository.Answer();
        await first;
        Assert.Equal(["read", "flag"], _settings.Actions.Row);

        // The own change comes back through the stream as well, and is as old as the first answer.
        await _settings.ReloadAsync();
        Assert.Equal(["read", "flag"], _settings.Actions.Row);
        Assert.Equal(0, _repository.Reads);

        _repository.Answer();
        await second;
        Assert.Equal("system", _settings.Theme);
        _repository.Answer();
        await third;
        Assert.Equal(["read", "flag"], _settings.Actions.Row);
        Assert.Equal("dark", _settings.Theme);
        await _settings.ReloadAsync();
        Assert.Equal(1, _repository.Reads);
    }

    [Fact]
    public async Task One_side_of_a_row_changes_without_the_other()
    {
        var saving = _settings.SetActionsAsync(new(SwipeLeft: "flag"));
        Assert.Equal(ActionSettings.Default with { SwipeLeft = "flag" }, _settings.Actions);
        _repository.Answer();
        await saving;
    }

    [Fact]
    public async Task A_folder_remembers_its_order_until_it_is_the_usual_one()
    {
        var (first, second) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await SaveAsync(_settings.SetFolderOrderAsync(first, "from", false));
        await SaveAsync(_settings.SetFolderOrderAsync(second, "size", true));
        Assert.Equal((new ListView(SortBy: "from", IsDescending: false), new ListView(SortBy: "size"), new ListView()), (_settings.ViewOf(first), _settings.ViewOf(second), _settings.ViewOf(null)));
        await SaveAsync(_settings.SetFolderOrderAsync(first, "receivedAt", true));
        Assert.Equal(second, Assert.Single(_settings.FolderOrders).FolderId);

        async Task SaveAsync(Task saving)
        {
            _repository.Answer();
            await saving;
        }
    }

    [Fact]
    public async Task Both_signatures_of_an_account_can_be_chosen_one_right_after_the_other()
    {
        var (account, other, signature) = (Guid.CreateVersion7(), new AccountSignatures(Guid.CreateVersion7(), Guid.CreateVersion7()), Guid.CreateVersion7());
        var first = _settings.SetSignaturesAsync(other);
        var second = _settings.SetSignaturesAsync(new(account, signature));
        var third = _settings.SetSignaturesAsync(_settings.Signatures.Single(entry => entry.AccountId == account) with { ForReply = signature });
        foreach (var saving in new[] { first, second, third })
        {
            _repository.Answer();
            await saving;
        }

        Assert.Equal([new(account, signature, signature), other], _settings.Signatures);
    }

    [Fact]
    public async Task What_was_read_before_a_change_does_not_hide_it()
    {
        var before = _repository.Stored with { Etag = "\"other\"" };
        var read = _repository.HoldRead();
        var reloading = _settings.ReloadAsync();
        var saving = _settings.SetActionsAsync(new(Row: ["read"]));
        _repository.Answer();
        await saving;
        read.SetResult(before);
        await reloading;
        Assert.Equal(["read"], _settings.Actions.Row);
    }

    [Fact]
    public async Task What_the_server_has_taken_is_shown_even_if_the_last_change_fails()
    {
        var first = _settings.SetThemeAsync("dark");
        var second = _settings.SetAccentAsync("green");
        _repository.Answer();
        await first;
        _repository.Fail();
        await second;
        Assert.Equal(("dark", "blue", true), (_settings.Theme, _settings.Accent, _settings.HasWriteError));
    }

    /// <summary>Stores each change when the test lets it answer.</summary>
    private sealed class SlowSettingsRepository : ISettingsRepository
    {
        private TaskCompletionSource _gate = new();
        private TaskCompletionSource<SettingsDocument>? _read;
        private int _version;

        public SettingsDocument Stored { get; private set; } = new(1, "\"0\"", new(new("system", "blue"), new("auto"),
            new(new("cozy", "senderImage", 1, true, "auto"), new("right"), new(5, false, true), new([], [], []), new("immediately", "next"), new(0, 0, 0), [], ActionSettings.Default),
            new("auto", ["monday"], new("08:00", "17:00"), 30, 15, false, false), new()), []);

        public int Reads { get; private set; }

        public void Answer() => Interlocked.Exchange(ref _gate, new()).SetResult();

        public void Fail() => Interlocked.Exchange(ref _gate, new()).SetException(new HttpRequestException("Gone for a moment."));

        public Task<SettingsDocument> GetAsync(CancellationToken cancellationToken)
        {
            Reads++;
            return _read?.Task ?? Task.FromResult(Stored);
        }

        public TaskCompletionSource<SettingsDocument> HoldRead() => _read = new();

        public async Task<SettingsDocument> SaveAsync(ViewSettingsPatch patch, CancellationToken cancellationToken)
        {
            await _gate.Task;
            var (values, appearance) = (Stored.Values, Stored.Values.Appearance);
            values = values with
            {
                Appearance = appearance with { Theme = patch.Appearance?.Theme ?? appearance.Theme, Accent = patch.Appearance?.Accent ?? appearance.Accent },
                Mail = values.Mail with
                {
                    Actions = values.Mail.Actions with { Row = patch.Mail?.Actions?.Row ?? values.Mail.Actions.Row },
                    Compose = values.Mail.Compose with { Signatures = patch.Mail?.Compose?.Signatures ?? values.Mail.Compose.Signatures }
                },
                ViewState = patch.ViewState?.Mail is { } state ? values.ViewState with { Mail = state } : values.ViewState
            };
            return Stored = Stored with { Etag = $"\"{++_version}\"", Values = values };
        }
    }
}
