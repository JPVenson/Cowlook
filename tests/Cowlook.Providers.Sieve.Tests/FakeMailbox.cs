using System.Text;
using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Protocol;

namespace Cowlook.Providers.Sieve.Tests;

/// <summary>The scripts of one mailbox in memory, with other programs that interfere.</summary>
internal sealed class FakeMailbox : IManageSieveClient
{
    private readonly Dictionary<string, byte[]> _scripts = new(StringComparer.Ordinal);

    public string? Active { get; set; }

    /// <summary>Runs before each command with its name and how often it was used before.</summary>
    public Action<string, int>? Interfere { get; set; }

    public List<string> Commands { get; } = [];

    public int Connections { get; private set; }

    public ManageSieveCapabilities Capabilities { get; set; } =
        new() { Extensions = Sample.MailcowExtensions, MaxRedirects = 100, Version = "1.0" };

    public string? this[string name]
    {
        get => _scripts.TryGetValue(name, out var content) ? Encoding.UTF8.GetString(content) : null;
        set
        {
            if (value is null)
            {
                _scripts.Remove(name);
            }
            else
            {
                _scripts[name] = Encoding.UTF8.GetBytes(value);
            }
        }
    }

    public Task<IManageSieveClient> ConnectAsync(FilterAccount account, CancellationToken cancellationToken)
    {
        Connections++;
        Commands.Clear();
        Command("CONNECT");
        return Task.FromResult<IManageSieveClient>(this);
    }

    public Task<IReadOnlyList<SieveScriptInfo>> ListScriptsAsync(CancellationToken cancellationToken)
    {
        Command("LISTSCRIPTS");
        return Task.FromResult<IReadOnlyList<SieveScriptInfo>>([.. _scripts.Keys.Select(name => new SieveScriptInfo(name, name == Active))]);
    }

    public Task<ReadOnlyMemory<byte>> GetScriptAsync(string name, CancellationToken cancellationToken)
    {
        Command("GETSCRIPT");
        return Task.FromResult<ReadOnlyMemory<byte>>(Existing(name).ToArray());
    }

    public Task<bool> HaveSpaceAsync(string name, long size, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<SieveCheckResult> CheckScriptAsync(ReadOnlyMemory<byte> script, CancellationToken cancellationToken)
    {
        Command("CHECKSCRIPT");
        return Task.FromResult(new SieveCheckResult(IsAccepted: true, ""));
    }

    public Task<SieveCheckResult> PutScriptAsync(string name, ReadOnlyMemory<byte> script, CancellationToken cancellationToken)
    {
        Command("PUTSCRIPT");
        Assert(name == "cowlook", "Only cowlook's own script may be written.");
        _scripts[name] = script.ToArray();
        return Task.FromResult(new SieveCheckResult(IsAccepted: true, ""));
    }

    public Task SetActiveAsync(string name, CancellationToken cancellationToken)
    {
        Command("SETACTIVE");
        Existing(name);
        Active = name;
        return Task.CompletedTask;
    }

    public Task RenameScriptAsync(string name, string newName, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task DeleteScriptAsync(string name, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task LogoutAsync()
    {
        Commands.Add("LOGOUT");
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private byte[] Existing(string name) => _scripts.TryGetValue(name, out var content)
        ? content
        : throw new ManageSieveException(ManageSieveError.NonExistent, "There is no such script.");

    private void Command(string command)
    {
        Interfere?.Invoke(command, Commands.Count(earlier => earlier == command));
        Commands.Add(command);
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
