namespace Cowlook.Client.Core.Services;

/// <summary>Keeps this tab up to date with what happens elsewhere.</summary>
public interface ILiveService
{
    /// <summary>Raised with the ids of messages that have just arrived in the inbox.</summary>
    event Action<IReadOnlyList<Guid>>? NewMail;

    event Action? ConnectionChanged;

    /// <summary>False while the server cannot be reached.</summary>
    bool IsConnected { get; }

    /// <summary>Listens until the session ends.</summary>
    Task RunAsync();
}
