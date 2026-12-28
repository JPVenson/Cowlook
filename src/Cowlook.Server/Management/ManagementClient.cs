using System.Globalization;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Cowlook.Server.Configuration;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Operations;

namespace Cowlook.Server.Management;

/// <summary>The command line: asks the running server and prints its answer.</summary>
internal sealed class ManagementClient(string rootDirectory, TextWriter output, TextWriter errors)
{
    /// <summary>Where the broker of an ordinary installation listens inside of its own container.</summary>
    private static readonly Uri Broker = new("http://127.0.0.1:8081/health");

    private readonly string _path = ManagementSocket.PathFor(rootDirectory);

    /// <returns>The exit code of the process.</returns>
    public async Task<int> RunAsync(OperatorCommand command)
    {
        if (command.Verb == OperatorVerb.Version)
        {
            output.WriteLine($"cowlook {BuildInfo.Id}");
            return ExitCodes.Success;
        }

        using var http = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            ConnectCallback = command.Verb == OperatorVerb.BrokerHealthCheck ? null : (_, cancellationToken) => ManagementSocket.ConnectAsync(_path, cancellationToken)
        })
        {
            BaseAddress = new("http://cowlook/"),

            // Emptying a large cache takes its time. A health check has none.
            Timeout = command.Verb is OperatorVerb.HealthCheck or OperatorVerb.BrokerHealthCheck ? TimeSpan.FromSeconds(10) : Timeout.InfiniteTimeSpan
        };
        try
        {
            return await RunAsync(http, command);
        }
        catch (HttpRequestException exception) when (exception.InnerException is SocketException or IOException || exception.StatusCode is null)
        {
            errors.WriteLine($"No server with the root directory {rootDirectory} answers. Is it running, and as the same user?");
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException)
        {
            errors.WriteLine($"The server could not do that: {exception.Message} Its log says why.");
        }

        return command.Verb is OperatorVerb.HealthCheck or OperatorVerb.BrokerHealthCheck ? ExitCodes.NotHealthy : ExitCodes.Unavailable;
    }

    private async Task<int> RunAsync(HttpClient http, OperatorCommand command)
    {
        switch (command.Verb)
        {
            case OperatorVerb.HealthCheck or OperatorVerb.BrokerHealthCheck:
                using (var response = await http.GetAsync(command.Verb == OperatorVerb.HealthCheck ? new(http.BaseAddress!, ManagementRoutes.Ready) : Broker))
                {
                    output.WriteLine(await response.Content.ReadAsStringAsync());
                    return response.IsSuccessStatusCode ? ExitCodes.Success : ExitCodes.NotHealthy;
                }

            case OperatorVerb.Status:
                var status = (await http.GetFromJsonAsync(ManagementRoutes.Status, ManagementJson.Default.SystemStatus))!;
                if (command.IsJson)
                {
                    output.WriteLine(JsonSerializer.Serialize(status, ManagementJson.Default.SystemStatus));
                }
                else
                {
                    Print(status);
                }

                return status.State == SystemStatus.Ok ? ExitCodes.Success : ExitCodes.NotHealthy;

            case OperatorVerb.List or OperatorVerb.Diagnose:
                var query = command.Address is null ? "" : $"?address={Uri.EscapeDataString(command.Address)}";
                var people = (await http.GetFromJsonAsync(ManagementRoutes.People + query, ManagementJson.Default.IReadOnlyListPersonStatus))!;
                if (command.Address is not null && people.Count == 0)
                {
                    return ReportUnknown(command.Address);
                }

                if (command.IsJson)
                {
                    output.WriteLine(JsonSerializer.Serialize(people, ManagementJson.Default.IReadOnlyListPersonStatus));
                }
                else if (command.Address is null)
                {
                    Print(people);
                }
                else
                {
                    Print(people[0]);
                }

                return ExitCodes.Success;

            case OperatorVerb.ExportAudit:
                await using (var lines = await http.GetStreamAsync($"{ManagementRoutes.Audit}?since={Uri.EscapeDataString(command.Since!.Value.ToString("O"))}"))
                using (var reader = new StreamReader(lines))
                {
                    while (await reader.ReadLineAsync() is { } line)
                    {
                        output.WriteLine(line);
                    }
                }

                return ExitCodes.Success;

            default:
                var isPurge = command.Verb == OperatorVerb.Purge;
                using (var response = await http.PostAsJsonAsync(isPurge ? ManagementRoutes.Purge : ManagementRoutes.EndSessions,
                    new PeopleRequest(command.Address, command.WithUserData), ManagementJson.Default.PeopleRequest))
                {
                    var count = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync(ManagementJson.Default.Int32);
                    if (count == 0 && command.Address is not null)
                    {
                        return ReportUnknown(command.Address);
                    }

                    var what = !isPurge ? "Sessions and access ended" : command.WithUserData ? "Everything removed" : "Cache removed";
                    output.WriteLine($"{what} for {(count == 1 ? "1 person" : $"{count} people")}.");
                    return ExitCodes.Success;
                }
        }
    }

    private int ReportUnknown(string address)
    {
        errors.WriteLine($"{address} has never signed in, or was removed.");
        return ExitCodes.NoSuchPerson;
    }

    private void Print(SystemStatus status)
    {
        output.WriteLine($"cowlook {status.Version}, running since {status.StartedAt:u}: {status.State}");
        foreach (var check in status.Checks)
        {
            output.WriteLine($"  {check.State,-9} {check.Name,-19} {check.Detail}");
        }

        if (status.Numbers is { } numbers)
        {
            output.WriteLine($"{numbers.People} people, {numbers.Grants} with access, {numbers.Sessions} sessions, {numbers.Streams} open streams, "
                + $"{numbers.Accounts} mailboxes in use, cached mail {ToMiB(numbers.CacheBytes)}, database {ToMiB(numbers.DatabaseBytes)}");
        }
    }

    private void Print(IReadOnlyList<PersonStatus> people)
    {
        var width = people.Select(person => person.Address.Length).Append(7).Max();
        output.WriteLine($"{"Address".PadRight(width)}  {"Last sign-in",-20}  Sessions  Access  Messages  Drafts  Waiting");
        foreach (var person in people)
        {
            output.WriteLine($"{person.Address.PadRight(width)}  {person.LastSignInAt,-20:u}  {person.Sessions,8}  {(person.HasAccess ? "yes" : "no"),-6}  {person.Messages,8}  {person.Drafts,6}  {person.WaitingSends,7}");
        }
    }

    private void Print(PersonStatus person)
    {
        output.WriteLine($"{person.Address} ({person.DisplayName ?? "no name"})");
        output.WriteLine($"  principal {person.PrincipalId}, account {person.AccountId}");
        output.WriteLine($"  here since {person.CreatedAt:u}, last sign-in {person.LastSignInAt:u}, last activity {person.LastActivityAt:u}");
        output.WriteLine($"  access to the mailbox: {(person.HasAccess ? "yes" : "no, it begins with the next sign-in")}; {person.Sessions} sessions");
        output.WriteLine($"  synchronisation: {person.Sync}, connection {person.Connection}{(person.Reason is null ? "" : $" ({person.Reason} since {person.Since:u})")}");
        output.WriteLine($"  known: {person.Folders} folders, {person.Messages} messages; {person.Drafts} drafts");
        output.WriteLine($"  outbox: {person.WaitingSends} waiting, {person.UndecidedSends} with an unknown fate");
    }

    private static string ToMiB(long? bytes) => bytes is { } value ? string.Create(CultureInfo.InvariantCulture, $"{value / 1048576.0:F1} MiB") : "unknown";
}
