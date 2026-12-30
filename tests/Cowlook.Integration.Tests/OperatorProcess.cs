using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Cowlook.Integration.Tests;

/// <summary>The executable as an operator starts it: a process of its own with an installation of its own.</summary>
internal sealed class OperatorProcess : IDisposable
{
    private readonly Dictionary<string, string> _environment;
    private readonly StringBuilder _log = new();
    private Process? _server;

    /// <param name="root">Root directory of the installation.</param>
    public OperatorProcess(CowlookServer server, string database, string root, string environment = "Development")
    {
        var (connectionString, password) = server.GetAccess(database);
        foreach (var directory in new[] { "secrets", "keys", "data" })
        {
            Directory.CreateDirectory(Path.Combine(root, directory));
        }

        File.WriteAllText(Path.Combine(root, "secrets", "db.password"), password);
        File.WriteAllText(Path.Combine(root, "secrets", "broker.token"), new string('t', 32));
        Port = FindFreePort();
        _environment = new()
        {
            ["ASPNETCORE_ENVIRONMENT"] = environment, ["ASPNETCORE_URLS"] = $"http://127.0.0.1:{Port}", ["COWLOOK_ROOT_DIRECTORY"] = root, ["COWLOOK_CONFIG_FILE"] = "",
            ["Cowlook__Storage__Database__ConnectionString"] = connectionString, ["Cowlook__Storage__MinFreeSpace"] = "1GiB",
            ["Cowlook__BackEnds__mailcow__Hostname"] = "localhost",
            ["Cowlook__BackEnds__mailcow__Imap__Port"] = $"{server.Mail.Imap.Port}", ["Cowlook__BackEnds__mailcow__Smtp__Port"] = $"{server.Submission.Port}",
            ["Cowlook__BackEnds__mailcow__Sieve__Port"] = $"{server.Mail.Sieve.Port}"
        };
        if (environment == "Development")
        {
            _environment["Cowlook__BackEnds__mailcow__Type"] = "imap";
            _environment["Cowlook__BackEnds__mailcow__Dav__BaseUrl"] = server.Calendars.BaseUrl.AbsoluteUri;
            _environment["Cowlook__Hosting__PublicUrl"] = $"http://localhost:{Port}/";
            _environment["Cowlook__Security__AllowInsecureCookies"] = "true";

            // The second server of the development environment is another one here, so that no test needs what runs beside it.
            _environment["Cowlook__BackEnds__neighbour__Imap__Port"] = $"{server.PartnerMail.Endpoint.Port}";
            _environment["Cowlook__BackEnds__neighbour__Smtp__Port"] = $"{server.PartnerSubmission.Port}";
            _environment["Cowlook__BackEnds__neighbour__Sieve__Port"] = $"{server.Mail.Sieve.Port}";
            _environment["Cowlook__BackEnds__neighbour__Dav__BaseUrl"] = server.PartnerCalendars.BaseUrl.AbsoluteUri;
        }
        else
        {
            _environment["Cowlook__BackEnds__mailcow__Type"] = "mailcow";
            _environment["Cowlook__BackEnds__mailcow__OAuth2__ClientId"] = "client";
            _environment["Cowlook__Hosting__PublicUrl"] = "https://webmail.example.test/";
        }
    }

    public int Port { get; }

    /// <summary>Everything the server wrote.</summary>
    public string Log
    {
        get
        {
            lock (_log)
            {
                return _log.ToString();
            }
        }
    }

    /// <summary>Runs a command and waits for its end.</summary>
    public async Task<(int ExitCode, string Output)> RunAsync(params string[] arguments)
    {
        using var process = Start(arguments);
        var errors = process.StandardError.ReadToEndAsync();
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, output + await errors);
    }

    /// <summary>Starts the server and waits until its health check is positive.</summary>
    public async Task StartServerAsync()
    {
        _server = Start(["serve"]);
        foreach (var reader in new[] { _server.StandardOutput, _server.StandardError })
        {
            _ = Task.Run(async () =>
            {
                while (await reader.ReadLineAsync() is { } line)
                {
                    lock (_log)
                    {
                        _log.Append(line).Append('\n');
                    }
                }
            });
        }

        for (var attempt = 0; (await RunAsync("healthcheck")).ExitCode != 0; attempt++)
        {
            if (attempt == 100 || _server.HasExited)
            {
                throw new InvalidOperationException($"The server did not start: {Log}");
            }

            await Task.Delay(200);
        }
    }

    /// <summary>Ends the server as a container is stopped.</summary>
    /// <returns>The exit code.</returns>
    public async Task<int> StopServerAsync()
    {
        using (var kill = Process.Start("kill", ["-TERM", $"{_server!.Id}"]))
        {
            await kill.WaitForExitAsync();
        }

        await _server.WaitForExitAsync();
        return _server.ExitCode;
    }

    public void Dispose()
    {
        if (_server is { HasExited: false })
        {
            _server.Kill();
        }

        _server?.Dispose();
    }

    private Process Start(string[] arguments)
    {
        // The settings of the development server lie beside the assembly.
        var start = new ProcessStartInfo("dotnet", [typeof(Program).Assembly.Location, .. arguments])
        {
            WorkingDirectory = AppContext.BaseDirectory, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var (key, value) in _environment)
        {
            start.Environment[key] = value;
        }

        return Process.Start(start)!;
    }

    private static int FindFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
