using System.Net;

namespace Cowlook.Client.Core.Services;

/// <summary>
/// Whom this tab works for, and for how long. All services share one instance, so the end of the session
/// reaches every one of them, whichever request noticed it.
/// </summary>
public sealed class ClientSession : IDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private readonly INavigator _navigator;

    public ClientSession(INavigator navigator)
    {
        _navigator = navigator;
        Lifetime = _lifetime.Token;
    }

    /// <summary>Raised once, before the browser leaves. Services drop what they hold.</summary>
    public event Action? Ended;

    /// <summary>Null until the bootstrap call has answered.</summary>
    public Guid? PrincipalId { get; private set; }

    /// <summary>Cancelled when the session ends or the tab closes.</summary>
    public CancellationToken Lifetime { get; }

    public void Begin(Guid principalId) => PrincipalId = principalId;

    public void End()
    {
        if (Lifetime.IsCancellationRequested)
        {
            return;
        }

        _lifetime.Cancel();
        PrincipalId = null;
        Ended?.Invoke();
        _navigator.OpenLogin();
    }

    /// <summary>Ends the session if the server no longer accepts it or now knows this browser as somebody else.</summary>
    public void EndIfRefused(Exception failure)
    {
        if (failure is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Conflict })
        {
            End();
        }
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
