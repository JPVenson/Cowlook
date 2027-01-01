using System.Diagnostics;
using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

internal sealed partial class MailcowSignInService(
    IPendingAuthorizationRepository pending, IAppPasswordRepository passwords, IAuditRepository audit, IUnitOfWork unitOfWork,
    IMailboxSignInService mailboxes, IBroker broker, BackEndOptions backEnd, HostingOptions hosting, PublicAddress address, TimeProvider clock,
    ILogger<MailcowSignInService> logger) : IMailcowSignInService
{
    public static readonly TimeSpan TimeLimit = TimeSpan.FromMinutes(10);

    public async Task<StartedSignIn> StartAsync(
        string? returnPath, bool isSharedComputer, string? correlation, CancellationToken cancellationToken)
    {
        var state = OneTimeSecret.Create();
        correlation = correlation is { Length: OneTimeSecret.Length } ? correlation : OneTimeSecret.Create();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
        pending.Add(OneTimeSecret.Hash(state), new(backEnd.Id, IsLocalPath(returnPath) ? returnPath! : "/", isSharedComputer, OneTimeSecret.Hash(correlation),
            clock.GetUtcNow() + TimeLimit));
        await transaction.CommitAsync(cancellationToken);

        var redirect = Uri.EscapeDataString($"{hosting.PublicUrl}auth/oauth/{backEnd.Id}/callback");
        return new(new(backEnd.WebUrl, $"oauth/authorize?response_type=code&scope=profile&state={address.Mark(state)}"
            + $"&client_id={Uri.EscapeDataString(backEnd.Mailcow.ClientId)}&redirect_uri={redirect}"), correlation);
    }

    public async Task<CompletedSignIn> CompleteAsync(
        string? state, string? code, string? correlation, ClientInfo client, CancellationToken cancellationToken)
    {
        try
        {
            var authorization = await TakeAsync(state, correlation, cancellationToken);
            if (authorization is null || code is not { Length: > 0 and <= 512 })
            {
                throw new SignInRefusedException(SignInReasons.StateInvalid);
            }

            var accepted = await RedeemAsync(code, cancellationToken);
            return new(await mailboxes.SignInAsync(accepted, new("mailcowOAuth", authorization.IsSharedComputer, client), cancellationToken), authorization.ReturnPath);
        }
        catch (SignInRefusedException refused)
        {
            await using var transaction = await unitOfWork.BeginAsync(cancellationToken);
            audit.Add(new(clock.GetUtcNow(), AuditEvents.SignInFailed, refused.Reason, ClientAddress: client.Address,
                UserAgent: client.UserAgent, TraceId: Activity.Current?.TraceId.ToString()));
            await transaction.CommitAsync(cancellationToken);
            throw;
        }
    }

    private async Task<PendingAuthorizationDto?> TakeAsync(string? state, string? correlation, CancellationToken cancellationToken)
    {
        state = ReturnRelay.Unmark(state);
        if (state is not { Length: OneTimeSecret.Length } || correlation is not { Length: OneTimeSecret.Length }
            || await pending.TakeAsync(OneTimeSecret.Hash(state), cancellationToken) is not { } authorization)
        {
            return null;
        }

        return authorization.BackEndId == backEnd.Id && clock.GetUtcNow() < authorization.ExpiresAt && OneTimeSecret.Matches(correlation, authorization.CorrelationHash) ? authorization : null;
    }

    private async Task<BrokerSignIn> RedeemAsync(string code, CancellationToken cancellationToken)
    {
        try
        {
            var held = await passwords.ListHeldAsync(cancellationToken);
            return await broker.SignInAsync(code, [.. held.Where(row => !row.IsWithdrawn).Select(row => row.GrantId)], cancellationToken);
        }
        catch (BrokerUnavailableException exception)
        {
            LogBroker(exception);
            throw new SignInRefusedException(SignInReasons.TemporarilyUnavailable);
        }
    }

    /// <summary>A path of this application, which no browser reads as another host.</summary>
    private static bool IsLocalPath(string? path) => path is { Length: > 0 and <= 1024 } && path[0] == '/'
        && !path.StartsWith("//", StringComparison.Ordinal) && !path.Contains('\\', StringComparison.Ordinal) && !path.Any(char.IsControl);


    [LoggerMessage(520, LogLevel.Error, "The broker cannot be used for a sign-in.", EventName = "BrokerUnavailable")]
    private partial void LogBroker(Exception exception);
}
