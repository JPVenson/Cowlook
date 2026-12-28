using System.Security.Cryptography;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Providers.Mailcow.Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace Cowlook.Providers.Mailcow.Broker;

/// <summary>The calls of the broker process. Only the server can reach them, and it has to know the shared token.</summary>
internal static partial class BrokerEndpoints
{
    public static void Map(IEndpointRouteBuilder routes, string token)
    {
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes($"Bearer {token}"));
        var group = routes.MapGroup("/v1").AddEndpointFilter(async (context, next) =>
            CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(Encoding.UTF8.GetBytes(context.HttpContext.Request.Headers.Authorization.ToString())), expected)
                ? await next(context)
                : Results.StatusCode(StatusCodes.Status401Unauthorized));

        group.MapPost("/sign-ins", SignInAsync);
        group.MapPost("/grants/sync", (SyncRequest request, GrantKeeper keeper) =>
            Results.Json(new GrantSync(keeper.Sync(request.Held.ToHashSet(StringComparer.Ordinal)), keeper.MailcowState), BrokerJson.Default.GrantSync));
        group.MapPost("/grants/{grantId}/check", async (string grantId, GrantKeeper keeper, CancellationToken cancellationToken) =>
            Results.Json(await keeper.CheckAsync(grantId, cancellationToken), BrokerJson.Default.GrantCheck));
        group.MapGet("/grants/{grantId}/mailbox", GetMailboxAsync);
        group.MapPost("/grants/{grantId}/release", (string grantId, GrantKeeper keeper) =>
        {
            keeper.Release(grantId);
            return Results.Accepted();
        });
        routes.MapGet("/health", () => Results.Text("ok"));
    }

    private static async Task<IResult> SignInAsync(SignInRequest request, MailcowOAuthClient oauth, GrantKeeper keeper,
        ILogger<GrantKeeper> logger, CancellationToken cancellationToken)
    {
        try
        {
            var profile = await oauth.RedeemAsync(request.Code, cancellationToken);
            return profile is null
                ? Refuse(SignInReasons.StateInvalid)
                : Results.Json(await keeper.SignInAsync(profile.Mailbox, profile.DisplayName, request.Held.ToHashSet(StringComparer.Ordinal), cancellationToken),
                    BrokerJson.Default.BrokerSignIn);
        }
        catch (SignInRefusedException refused)
        {
            LogRefused(logger, refused.Reason);
            return Refuse(refused.Reason);
        }
        catch (MailcowRefusedException exception)
        {
            LogMisconfigured(logger, exception.Message);
            return Refuse(SignInReasons.ConfigurationError);
        }
        catch (MailcowUnavailableException exception)
        {
            LogUnavailable(logger, exception);
            return Refuse(SignInReasons.TemporarilyUnavailable);
        }
    }

    private static async Task<IResult> GetMailboxAsync(
        string grantId, GrantList grants, SenderDirectory senders, ILogger<GrantKeeper> logger, CancellationToken cancellationToken)
    {
        if (grants.Find(grantId) is not { State: GrantState.Current } grant)
        {
            return Results.NotFound();
        }

        try
        {
            return await senders.FindAsync(grant.Mailbox, cancellationToken) is { } details
                ? Results.Json(details, BrokerJson.Default.MailboxDetails)
                : Results.NotFound();
        }
        catch (Exception exception) when (exception is MailcowUnavailableException or MailcowRefusedException)
        {
            LogUnavailable(logger, exception);
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static IResult Refuse(string reason) =>
        Results.Json(new Refusal(reason), BrokerJson.Default.Refusal, statusCode: StatusCodes.Status403Forbidden);

    [LoggerMessage(610, LogLevel.Information, "Sign-in refused: {Reason}.", EventName = "SignInGateRefused")]
    private static partial void LogRefused(ILogger logger, string reason);

    [LoggerMessage(611, LogLevel.Error, "{Message}", EventName = "MailcowApiRejected")]
    private static partial void LogMisconfigured(ILogger logger, string message);

    [LoggerMessage(612, LogLevel.Warning, "mailcow did not answer.", EventName = "MailcowApiUnavailable")]
    private static partial void LogUnavailable(ILogger logger, Exception exception);
}
