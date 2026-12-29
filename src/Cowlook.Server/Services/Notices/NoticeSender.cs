using System.Text.Json;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Notices;

/// <summary>Sends notices to the browsers of a person, and forgets a browser that does not want them any more.</summary>
internal sealed partial class NoticeSender(IPushTargetRepository targets, PushClient client, ILogger<NoticeSender> logger)
{
    private static readonly TimeSpan BeforeRetry = TimeSpan.FromSeconds(3);
    private const int MaxTitle = 160;
    private const int MaxBody = 400;

    /// <param name="write">The notice, with details or without.</param>
    /// <returns>How many browsers will get it.</returns>
    public async Task<int> SendAsync(PrincipalScope scope, IEnumerable<PushTargetDto> browsers, Func<bool, Notice> write, TimeSpan keepFor, CancellationToken cancellationToken)
    {
        var taken = 0;
        foreach (var browser in browsers)
        {
            var notice = write(browser.ShowsDetails);
            var text = JsonSerializer.SerializeToUtf8Bytes(notice with { Title = Shorten(notice.Title, MaxTitle), Body = Shorten(notice.Body, MaxBody) }, JsonSerializerOptions.Web);
            var content = PushCipher.Encrypt(text, browser.Key, browser.Secret);
            var outcome = await client.SendAsync(browser.Endpoint, content, keepFor, cancellationToken);
            if (outcome == PushOutcome.Failed)
            {
                await Task.Delay(BeforeRetry, cancellationToken);
                outcome = await client.SendAsync(browser.Endpoint, content, keepFor, cancellationToken);
            }

            if (outcome == PushOutcome.Gone)
            {
                await targets.DeleteAsync(scope, browser.SessionId, cancellationToken);
            }

            taken += outcome == PushOutcome.Taken ? 1 : 0;
            LogOutcome(notice.Kind, new Uri(browser.Endpoint).Host, outcome);
        }

        return taken;
    }

    private static string Shorten(string text, int length) => text.Length <= length ? text : $"{text[..(length - 1)].TrimEnd()}…";

    [LoggerMessage(980, LogLevel.Debug, "A notice ({Kind}) for {Service}: {Outcome}.")]
    private partial void LogOutcome(string kind, string service, PushOutcome outcome);
}
