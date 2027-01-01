using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Exports;
using Cowlook.Server.Services.Mail;
using Cowlook.Server.Services.Sync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace Cowlook.Tests;

public sealed class FolderExportTests : IDisposable
{
    private static readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private static readonly PrincipalScope _person = new(new(Guid.CreateVersion7()));
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, $"export-{Guid.NewGuid():N}");
    private readonly ExportTurns _turns = new();

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task A_message_the_mail_server_does_not_hand_out_is_named_and_does_not_stop_the_others()
    {
        var box = new Mailbox("One", "Dam/aged", "Gone", "Four");
        box.Failures[2] = () => new BackEndRefusedException("FETCH failed");
        box.Failures[3] = () => new ResourceNotFoundException("message");
        var (entries, _) = await ExportAsync(box);
        Assert.Equal(["2026-01-01 0001 One.eml", "2026-01-01 0004 Four.eml", "Left out.txt"], entries.Keys);
        Assert.Equal("Letter 4", entries["2026-01-01 0004 Four.eml"]);
        Assert.Contains("\r\n2026-01-01 0002 Dam_aged.eml\r\n", entries["Left out.txt"], StringComparison.Ordinal);
        Assert.DoesNotContain("Gone", entries["Left out.txt"], StringComparison.Ordinal);
        Assert.All(box.Priorities, priority => Assert.Equal(JobPriority.Fill, priority));
    }

    [Fact]
    public async Task A_lost_connection_is_tried_again_and_a_mail_server_that_is_gone_ends_it()
    {
        var box = new Mailbox("One", "Two", "Three", "Four", "Five");
        var count = 0;
        box.Failures[1] = () => ++count == 1 ? new BackEndUnavailableException("Restart") : null;
        box.Failures[2] = () => new BackEndUnavailableException("It hangs up at this one");
        var (entries, _) = await ExportAsync(box);
        Assert.Equal(5, entries.Count);
        Assert.Contains("0002 Two.eml", entries["Left out.txt"], StringComparison.Ordinal);

        box.Failures[3] = box.Failures[4] = box.Failures[2];
        await Assert.ThrowsAsync<BackEndUnavailableException>(() => ExportAsync(box));
        Assert.False(_turns.IsTaken(_person.PrincipalId));
    }

    [Fact]
    public async Task One_folder_at_a_time_and_a_cut_connection_makes_room()
    {
        var box = new Mailbox("One", "Two");
        var service = Create(box);
        Assert.Equal("ready", (await service.CheckAsync(_person, box.Folder.Id.Value, _token)).State);
        var first = await service.PrepareAsync(_person, box.Folder.Id.Value, _token);
        Assert.Equal("running", (await service.CheckAsync(_person, box.Folder.Id.Value, _token)).State);
        Assert.Equal("rate-limited", (await Assert.ThrowsAsync<RequestRefusedException>(() => service.PrepareAsync(_person, box.Folder.Id.Value, _token))).Code);
        var turn = first.Turn;
        using var cut = new CancellationTokenSource();
        box.Failures[1] = () =>
        {
            cut.Cancel();
            return null;
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.WriteAsync(first, new MemoryStream(), cut.Token));
        Assert.Single(box.Priorities);

        // The end of one that is over does not end the next one.
        using var second = (await service.PrepareAsync(_person, box.Folder.Id.Value, _token)).Turn;
        turn.Dispose();
        Assert.True(_turns.IsTaken(_person.PrincipalId));

        box.Folder = box.Folder with { Cursor = new(1, 9, 0, CoveredFrom: 5) };
        second.Dispose();
        Assert.Equal("incomplete", (await service.CheckAsync(_person, box.Folder.Id.Value, _token)).State);
        await Assert.ThrowsAsync<BackEndUnavailableException>(() => service.PrepareAsync(_person, box.Folder.Id.Value, _token));
        Assert.False(_turns.IsTaken(_person.PrincipalId));
    }

    [Fact]
    public async Task Names_are_short_different_and_harmless()
    {
        var box = new Mailbox(new string('ä', 300), "a\u202Egpj.exe\u061C\u2028/../b", "Same", "") { IsAtOnce = true };
        box.Subjects.Add("same");
        var (entries, name) = await ExportAsync(box);
        Assert.Equal("Work_Home.zip", name);
        Assert.Equal(["2026-01-01 0000 " + new string('ä', 80) + ".eml", "2026-01-01 0000 agpj.exe_.._b.eml", "2026-01-01 0000 Same.eml", "2026-01-01 0000.eml", "2026-01-01 0000 same (1).eml"], entries.Keys);
        Assert.All(entries.Keys, entry => Assert.InRange(entry.Length, 1, 100));
    }

    private async Task<(Dictionary<string, string> Entries, string Name)> ExportAsync(Mailbox box)
    {
        var service = Create(box);
        var export = await service.PrepareAsync(_person, box.Folder.Id.Value, _token);
        using var target = new MemoryStream();
        await service.WriteAsync(export, target, _token);
        await using var archive = new ZipArchive(target, ZipArchiveMode.Read);
        var entries = new Dictionary<string, string>();
        foreach (var entry in archive.Entries)
        {
            using var reader = new StreamReader(await entry.OpenAsync(_token));
            entries.Add(entry.FullName, await reader.ReadToEndAsync(_token));
        }

        return (entries, export.Name);
    }

    private FolderExportService Create(Mailbox box)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-GB");
        var texts = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider().GetRequiredService<IStringLocalizer<ExportTexts>>();
        return new(Fake.Of<IMessageRepository>(box), Fake.Of<IFolderRepository>(box), Fake.Of<IMailboxEngine>(box), new(new StorageOptions(_root, "", null!, 0, 0)), _turns, texts, new QuickClock());
    }

    /// <summary>Waits for nothing.</summary>
    private sealed class QuickClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => base.CreateTimer(callback, state, TimeSpan.Zero, period);
    }

    /// <summary>The store and the mail server. The number of a message is its UID.</summary>
    public sealed class Mailbox(params string[] subjects)
    {
        private readonly List<MessageId> _ids = [.. Enumerable.Range(0, 20).Select(_ => Guid.CreateVersion7()).Order().Select(id => new MessageId(id))];

        public List<string> Subjects { get; } = [.. subjects];
        public Dictionary<long, Func<Exception?>> Failures { get; } = [];
        public List<JobPriority> Priorities { get; } = [];
        public bool IsAtOnce { get; init; }
        public FolderDto Folder { get; set; } = new(new(Guid.CreateVersion7()), new(Guid.CreateVersion7()), "Work/Home", null, null, 4, 0, true, false, "Work", new(1, 9, 0, CoveredFrom: 1), 1, null);

        public object? Answer(MethodInfo method, object?[] args)
        {
            switch (method.Name)
            {
                case nameof(IFolderRepository.FindAsync):
                    return Task.FromResult<FolderDto?>(Folder);
                case nameof(IMessageRepository.ListPlacesAsync):
                    return Task.FromResult<IReadOnlyList<MessagePlaceDto>>([.. Subjects.Select((_, index) => new MessagePlaceDto(_ids[index], default, Folder.Id, TimeOf(index), false))]);
                case nameof(IMessageRepository.ListAsync):
                    return Task.FromResult<IReadOnlyList<MessageDto>>([.. ((IEnumerable<MessageId>)args[1]!).Select(id => _ids.IndexOf(id)).Select(index => new MessageDto(
                        _ids[index], Folder.AccountId, Folder.Id, default, index + 1, Subjects[index], null, [], 0, TimeOf(index), null, 8, null, true, false, false, false, false, false, 0, false, null, []))]);
                case nameof(IMailboxEngine.RunAsync):
                    Priorities.Add((JobPriority)args[1]!);
                    var work = (Delegate)args[2]!;
                    return work.DynamicInvoke(Fake.Of<IMailStore>(this), null);
                case nameof(IMailStore.ReadContentAsync):
                    var uid = (long)args[2]!;
                    return Failures.GetValueOrDefault(uid)?.Invoke() is { } failure ? Task.FromException(failure) : ((Stream)args[3]!).WriteAsync(System.Text.Encoding.ASCII.GetBytes($"Letter {uid}")).AsTask();
                default:
                    throw new NotSupportedException(method.Name);
            }
        }

        private DateTimeOffset TimeOf(int index) => new(2026, 1, 1, 0, IsAtOnce ? 0 : index + 1, 0, TimeSpan.Zero);
    }

    public class Fake : DispatchProxy
    {
        private Mailbox? _box;

        public static T Of<T>(Mailbox box)
            where T : class
        {
            var fake = Create<T, Fake>();
            ((Fake)(object)fake)._box = box;
            return fake;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => _box!.Answer(targetMethod!, args ?? []);
    }
}
