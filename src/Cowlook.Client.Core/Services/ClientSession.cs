using System.Net;
using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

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

    /// <summary>Drops everything and leaves.</summary>
    /// <param name="nextUrl">Where to, or null for the login page.</param>
    public void End(string? nextUrl = null) => Leave(() => _navigator.Leave(nextUrl ?? Routes.Login));

    /// <summary>
    /// Leaves if the failure means that this tab has lost its session. Any other refusal, a conflict for example,
    /// is for the caller to report.
    /// </summary>
    public void EndIfRefused(Exception failure)
    {
        switch (failure)
        {
            case ApiException { Problem.Code: ProblemCodes.PrincipalChanged }:
                // Somebody else signed in in another tab. Start again as that person.
                Leave(_navigator.Reload);
                break;
            case ApiException { Problem: { Code: ProblemCodes.Unauthenticated, Reason: { } reason } } when reason != SignInReasons.None:
                // Somebody who comes back to an ended session should learn why it has ended.
                End($"{Routes.SignedOut}?reason={reason}");
                break;
            case ApiException { StatusCode: HttpStatusCode.Unauthorized }:
            case ApiException { StatusCode: HttpStatusCode.Forbidden, Problem: null }:
                End();
                break;
        }
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    private void Leave(Action navigate)
    {
        if (Lifetime.IsCancellationRequested)
        {
            return;
        }

        _lifetime.Cancel();
        PrincipalId = null;
        Ended?.Invoke();
        navigate();
    }
}
