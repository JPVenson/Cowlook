using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Sends a file until everything in it is done. A large one takes several requests.</summary>
internal static class FileImport
{
    /// <param name="send">Gets where to begin.</param>
    /// <param name="progressed">Told how far it is, as often as that is known.</param>
    /// <param name="offline">What to call it if there is no answer.</param>
    /// <returns>What became of the entries, and what went wrong. Both if it stopped in the middle.</returns>
    public static async Task<(ImportResponse? Result, string? Problem)> RunAsync(ClientSession session, Func<int, Task<ImportResponse>> send, Action<ImportResponse> progressed, string offline)
    {
        ImportResponse? all = null;
        try
        {
            do
            {
                var part = await send(all?.Next ?? 0);
                all = part with { Created = part.Created + (all?.Created ?? 0), Existing = part.Existing + (all?.Existing ?? 0), Failed = part.Failed + (all?.Failed ?? 0) };
                progressed(all);
            }
            while (all.Next is not null);
            return (all, null);
        }
        catch (Exception exception) when (RequestFailure.Matches(exception))
        {
            session.EndIfRefused(exception);
            return (all, (exception as ApiException)?.Problem?.Code ?? offline);
        }
    }
}
