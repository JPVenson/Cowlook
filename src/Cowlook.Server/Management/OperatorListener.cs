using System.Net.Sockets;

namespace Cowlook.Server.Management;

/// <summary>
/// Answers the commands of the operator. It is a small web server of its own beside the public one, so no mistake in a route can
/// ever show one of these answers to the outside.
/// </summary>
internal abstract partial class OperatorListener(string path, ILoggerFactory loggers) : IHostedService, IAsyncDisposable
{
    private readonly ILogger _logger = loggers.CreateLogger<OperatorListener>();
    private WebApplication? _application;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (await IsInUseAsync(cancellationToken))
        {
            // Another process with the same root directory. Whatever else they share decides which of them may run.
            LogInUse(path);
            return;
        }

        try
        {
            File.Delete(path); // left behind by a process that was killed
            var builder = WebApplication.CreateEmptyBuilder(new());
            builder.WebHost.UseKestrelCore().ConfigureKestrel(kestrel =>
            {
                kestrel.AddServerHeader = false;
                kestrel.ListenUnixSocket(path);
            });
            builder.Services.AddSingleton(loggers);
            builder.Services.AddRoutingCore();
            var application = builder.Build();
            application.UseRouting();
            Map(application);
            await application.StartAsync(cancellationToken);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            _application = application;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SocketException)
        {
            // Mail works without it, so this is no reason not to start.
            LogFailure(path, exception.Message);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_application is not null)
        {
            await _application.StopAsync(cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_application is not null)
        {
            await _application.DisposeAsync();
        }
    }

    protected abstract void Map(IEndpointRouteBuilder routes);

    private async Task<bool> IsInUseAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await ManagementSocket.ConnectAsync(path, cancellationToken);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    [LoggerMessage(120, LogLevel.Warning, "Another process answers at {Path}. The commands of the operator reach that one.")]
    private partial void LogInUse(string path);

    [LoggerMessage(121, LogLevel.Error, "The commands of the operator do not work, because {Path} cannot be opened: {Reason}")]
    private partial void LogFailure(string path, string reason);
}
