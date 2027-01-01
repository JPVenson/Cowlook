using System.Text.Json;
using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class SogoImportService(ISogoImportRepository repository, IFilterService filters, ISenderService senders, ClientSession session, TimeProvider clock) : ISogoImportService
{
    public Task<(SogoImport? Found, string? Problem)> LookAsync(Guid accountId, JsonElement? settings) =>
        RunAsync(token => repository.PreviewAsync(accountId, new(settings, clock.LocalTimeZone.Id), token));

    public async Task<(SogoImportResult? Result, string? Problem)> TakeAsync(Guid accountId, SogoImport seen, JsonElement? settings, bool takesFilters, IReadOnlyList<string> signatures)
    {
        var answer = await RunAsync(token => repository.TakeAsync(accountId, new(seen.Version, takesFilters, signatures, settings, clock.LocalTimeZone.Id), token));

        // Also after a failure, because a part of it can have happened.
        await Task.WhenAll(takesFilters ? filters.LoadAsync() : Task.CompletedTask, signatures.Count != 0 ? senders.ReloadAsync() : Task.CompletedTask);
        return answer;
    }

    private async Task<(T? Answer, string? Problem)> RunAsync<T>(Func<CancellationToken, Task<T>> work)
        where T : class
    {
        try
        {
            return (await work(session.Lifetime), null);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            session.EndIfRefused(exception);
            return (null, (exception as ApiException)?.Problem?.Code ?? ProblemCodes.ProviderUnreachable);
        }
    }
}
