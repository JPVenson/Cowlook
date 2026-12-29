using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Tests;

/// <summary>What a service of the browser needs around it: an address bar that goes nowhere and a stream the test speaks for.</summary>
internal sealed class FakeTab : INavigator, ILiveService
{
    public event Action<IReadOnlyList<Guid>>? NewMail { add { } remove { } }
    public event Action? ConnectionChanged { add { } remove { } }
    public event Action<ChangeEvent>? ChangeReceived;

    public bool IsConnected => true;

    public Task RunAsync() => Task.CompletedTask;

    public void Raise(string type) => ChangeReceived?.Invoke(new(Guid.Empty, type, "2"));

    public void OpenLogin()
    {
    }

    public void Visit(string address)
    {
    }

    public void Reload()
    {
    }

    public void Leave(string address)
    {
    }
}
