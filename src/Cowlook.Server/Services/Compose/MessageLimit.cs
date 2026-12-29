using Cowlook.Core.Errors;
using Cowlook.Core.Mail;
using Microsoft.Extensions.Caching.Memory;

namespace Cowlook.Server.Services.Compose;

/// <summary>The size of the largest message a mail server takes. An administrator changes it once in years, so it is asked for once an hour.</summary>
internal sealed class MessageLimit(IMailTransport transport, IMemoryCache cache)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    /// <summary>Until the next attempt with a mail server that does not answer.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromMinutes(1);

    /// <summary>Somebody waits for the form. Without the limit the mail server refuses what is too large, only later.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    /// <returns>Bytes, or null if there is no limit or nobody knows it right now.</returns>
    public async Task<long?> FindAsync(string backEndId, CancellationToken cancellationToken)
    {
        var key = (typeof(MessageLimit), backEndId);
        if (cache.TryGetValue(key, out long? known))
        {
            return known;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Patience);
        try
        {
            var size = await transport.GetMaxSizeAsync(backEndId, limit.Token);
            return cache.Set(key, size == 0 ? null : (long?)size, Lifetime);
        }
        catch (Exception exception) when (exception is BackEndUnavailableException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return cache.Set(key, (long?)null, Pause);
        }
    }
}
