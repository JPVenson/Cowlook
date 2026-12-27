namespace Cowlook.Server.Services.Development;

internal sealed class DevelopmentSignInService(
    IPrincipalService principals, IDevelopmentMailboxService mailbox, ISessionService sessions) : IDevelopmentSignInService
{
    public const string BackEndId = "development";

    public static SignInIdentity IdentityFor(string name) => new(BackEndId, BackEndType: "demo", Subject: name,
        Address: $"{name}@example.test", DisplayName: "Development user", AccountDisplayName: "Development mailbox");

    public async Task<CreatedSession> SignInAsync(bool isSharedComputer, CancellationToken cancellationToken)
    {
        var scope = await principals.FindOrCreateAsync(IdentityFor("development"), cancellationToken);
        await mailbox.PrepareAsync(scope, cancellationToken);
        return await sessions.CreateAsync(scope, authenticator: "development", isSharedComputer, cancellationToken);
    }
}
