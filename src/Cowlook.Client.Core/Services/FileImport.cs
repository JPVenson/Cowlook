using Cowlook.Client.Core.Repositories;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Sends files one after the other until everything in them is done. A large one takes several requests.</summary>
internal static class FileImport
{
    /// <summary>The server takes no more, neither for a calendar nor for an address book.</summary>
    private const long UsualBytes = 10 * 1024 * 1024;

    /// <param name="send">Gets a file and where to begin in it.</param>
    /// <param name="progressed">Told how far it is, as often as that is known.</param>
    /// <param name="unreadable">What the server calls a file that is none of this kind.</param>
    /// <param name="offline">What to call it if there is no answer.</param>
    /// <param name="maxBytes">What the server takes of another kind of file.</param>
    public static async Task<ImportOutcome> RunAsync(ClientSession session, IReadOnlyList<LocalFile> files, Func<byte[], int, Task<ImportResponse>> send, Action<ImportProgress> progressed,
        string unreadable, string offline, long maxBytes = UsualBytes)
    {
        ImportResponse? all = null;
        List<RefusedFile> refused = [];
        foreach (var (index, file) in files.Index())
        {
            progressed(new(index, null));
            var (result, problem) = file.Size > maxBytes ? (null, ProblemCodes.LimitExceeded)
                : await SendAsync(session, file, send, part => progressed(new(index, part)), unreadable, offline);
            all = result is null ? all : Add(all, result) with { Total = result.Total + (all?.Total ?? 0) };
            if (problem is ProblemCodes.NoCalendar or ProblemCodes.NoContacts or ProblemCodes.NoMessages or ProblemCodes.LimitExceeded or ProblemCodes.PayloadTooLarge)
            {
                // This one is no good. The others may be.
                refused.Add(new(file.Name, problem));
            }
            else if (problem is not null)
            {
                return new(all, refused, problem);
            }
        }

        return new(all, refused, null);
    }

    private static async Task<(ImportResponse? Result, string? Problem)> SendAsync(
        ClientSession session, LocalFile file, Func<byte[], int, Task<ImportResponse>> send, Action<ImportResponse> progressed, string unreadable, string offline)
    {
        ImportResponse? all = null;
        try
        {
            if (await file.ReadAsync(session.Lifetime) is not { } content)
            {
                return (null, unreadable);
            }

            do
            {
                all = Add(all, await send(content, all?.Next ?? 0));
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

    private static ImportResponse Add(ImportResponse? before, ImportResponse part) => before is null ? part
        : part with { Created = part.Created + before.Created, Existing = part.Existing + before.Existing, Failed = part.Failed + before.Failed };
}
