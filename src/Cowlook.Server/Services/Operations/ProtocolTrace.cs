using System.Collections.Concurrent;
using System.Globalization;
using Cowlook.Core.Configuration;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Operations;

/// <summary>
/// Writes the dialogues of the mailboxes named in <c>Diagnostics:ProtocolTrace:Accounts</c> into files that only this server's user can
/// read. It ends by itself a day after the start, a file has a greatest size, and after a week it is deleted (architecture/12, section 4.16).
/// </summary>
internal sealed partial class ProtocolTrace(
    DiagnosticsOptions options, StorageOptions storage, IServiceScopeFactory scopes, TimeProvider clock, ILogger<ProtocolTrace> logger) : IProtocolTrace, IHostedService, IDisposable
{
    private const long MaxSize = 50 << 20;
    private static readonly TimeSpan Duration = TimeSpan.FromHours(24);
    private static readonly TimeSpan KeptFor = TimeSpan.FromDays(7);

    private readonly HashSet<string> _mailboxes = new(options.TracedAccounts, StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Lazy<TraceFile>> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly DateTimeOffset _startedAt = clock.GetUtcNow();
    private int _connections;

    /// <summary>Null if nothing is written.</summary>
    public DateTimeOffset? End => _mailboxes.Count == 0 ? null : _startedAt + Duration;

    public string DirectoryPath { get; } = Path.Combine(storage.DataDirectory, "traces");

    public ITraceWriter? Open(string mailbox, string protocol)
    {
        if (!_mailboxes.Contains(mailbox) || clock.GetUtcNow() >= _startedAt + Duration)
        {
            return null;
        }

        var file = _files.GetOrAdd(mailbox, name => new(() => new(PathOf(name), _startedAt + Duration, clock))).Value;
        return new Connection(file, $"{protocol}#{Interlocked.Increment(ref _connections)}");
    }

    public void DeleteOld()
    {
        foreach (var file in Directory.Exists(DirectoryPath) ? new DirectoryInfo(DirectoryPath).GetFiles("*.log") : [])
        {
            if (clock.GetUtcNow() - file.LastWriteTimeUtc > KeptFor)
            {
                file.Delete();
            }
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_mailboxes.Count == 0)
        {
            return;
        }

        LogStart(string.Join(", ", _mailboxes), DirectoryPath, _startedAt + Duration);
        await using var scope = scopes.CreateAsyncScope();
        await using var transaction = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken);
        foreach (var mailbox in _mailboxes)
        {
            scope.ServiceProvider.GetRequiredService<IAuditRepository>().Add(new(_startedAt, AuditEvents.TraceStarted) { Detail = mailbox });
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void Dispose()
    {
        foreach (var file in _files.Values.Where(file => file.IsValueCreated))
        {
            file.Value.Dispose();
        }
    }

    /// <summary>An address may have signs in it that no file name should have.</summary>
    private string PathOf(string mailbox) => Path.Combine(DirectoryPath, string.Create(CultureInfo.InvariantCulture,
        $"{string.Concat(mailbox.Select(sign => char.IsAsciiLetterOrDigit(sign) || sign is '@' or '.' or '-' ? sign : '_'))}-{_startedAt:yyyyMMdd-HHmmss}.log"));

    [LoggerMessage(965, LogLevel.Warning, "What the servers say about {Mailboxes} is written to {Directory} until {End:u}, without passwords and content.", EventName = "TraceStarted")]
    private partial void LogStart(string mailboxes, string directory, DateTimeOffset end);

    private sealed class Connection(TraceFile file, string name) : ITraceWriter
    {
        public void WriteClient(string line) => file.Write($"{name} C: {line}");

        public void WriteServer(string line) => file.Write($"{name} S: {line}");
    }

    private sealed class TraceFile : IDisposable
    {
        private readonly Lock _gate = new();
        private readonly DateTimeOffset _end;
        private readonly TimeProvider _clock;
        private StreamWriter? _writer;

        public TraceFile(string path, DateTimeOffset end, TimeProvider clock)
        {
            (_end, _clock) = (end, clock);
            var file = new FileStreamOptions { Mode = FileMode.Append, Access = FileAccess.Write, Share = FileShare.Read };
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                file.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            _writer = new(new FileStream(path, file));
        }

        public void Write(string line)
        {
            var now = _clock.GetUtcNow();
            lock (_gate)
            {
                if (_writer is null)
                {
                    return;
                }

                var isFull = _writer.BaseStream.Length > MaxSize;
                try
                {
                    _writer.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{now:HH:mm:ss.fff} {(isFull ? "The greatest size is reached." : now >= _end ? "The day is over." : Clean(line))}"));
                    _writer.Flush();
                }
                catch (IOException)
                {
                    // The disk is full. The trace is the first thing cowlook can do without.
                    isFull = true;
                }

                if (isFull || now >= _end)
                {
                    Close();
                }
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                Close();
            }
        }

        /// <summary>A server must not be able to write lines of its own.</summary>
        private static string Clean(string line) => line.Any(char.IsControl) ? string.Concat(line.Select(sign => char.IsControl(sign) ? '?' : sign)) : line;

        private void Close()
        {
            try
            {
                _writer?.Dispose();
            }
            catch (IOException)
            {
                // What was not written is lost.
            }

            _writer = null;
        }
    }
}
