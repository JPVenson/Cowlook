using System.Text.Json;
using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

public sealed class SogoImportService(ISogoImportRepository repository, IFilterService filters, ISenderService senders, ClientSession session, TimeProvider clock) : ISogoImportService
{
    public async Task<(SogoImport? Found, string? Problem)> LookAsync(Guid accountId, JsonElement? settings)
    {
        var (found, problem, _) = await RunAsync(token => repository.PreviewAsync(accountId, new(settings, clock.LocalTimeZone.Id), token));
        return (found, problem);
    }

    public async Task<(SogoImportResult? Result, string? Problem, string? Detail)> TakeAsync(Guid accountId, SogoImport seen, JsonElement? settings, bool takesFilters, IReadOnlyList<string> signatures)
    {
        var answer = await RunAsync(token => repository.TakeAsync(accountId, new(seen.Version, takesFilters, signatures, settings, clock.LocalTimeZone.Id), token));

        // Also after a failure, because a part of it can have happened.
        await Task.WhenAll(takesFilters ? filters.LoadAsync() : Task.CompletedTask, signatures.Count != 0 ? senders.ReloadAsync() : Task.CompletedTask);
        return answer;
    }

    private async Task<(T? Answer, string? Problem, string? Detail)> RunAsync<T>(Func<CancellationToken, Task<T>> work)
        where T : class
    {
        try
        {
            return (await work(session.Lifetime), null, null);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            session.EndIfRefused(exception);
            var problem = (exception as ApiException)?.Problem;
            return (null, problem?.Code ?? ProblemCodes.ProviderUnreachable, problem?.Detail);
        }
    }
}
