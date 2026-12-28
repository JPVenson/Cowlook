using Microsoft.JSInterop;

namespace Cowlook.Client.Services;

/// <summary>A script file beside a component. What it does is always an extra: the application works on if it fails.</summary>
internal sealed class ScriptModule(IJSRuntime script, string path) : IAsyncDisposable
{
    private Task<IJSObjectReference?>? _module;

    /// <returns>Whether the function has run.</returns>
    public async Task<bool> RunAsync(string function, params object?[] arguments)
    {
        try
        {
            if (await LoadAsync() is not { } module)
            {
                return false;
            }

            await module.InvokeVoidAsync(function, arguments);
            return true;
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException or OperationCanceledException)
        {
            return false;
        }
    }

    /// <returns>What the function returns, or the fallback if it fails.</returns>
    public async Task<T> GetAsync<T>(string function, T fallback, params object?[] arguments)
    {
        try
        {
            return await LoadAsync() is { } module ? await module.InvokeAsync<T>(function, arguments) : fallback;
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException or OperationCanceledException)
        {
            return fallback;
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_module is not null && await _module is { } module)
            {
                await module.DisposeAsync();
            }
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException)
        {
            // The page is gone, and the module with it.
        }
    }

    private Task<IJSObjectReference?> LoadAsync() => _module ??= ImportAsync();

    private async Task<IJSObjectReference?> ImportAsync()
    {
        try
        {
            return await script.InvokeAsync<IJSObjectReference>("import", path);
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException)
        {
            return null;
        }
    }
}
