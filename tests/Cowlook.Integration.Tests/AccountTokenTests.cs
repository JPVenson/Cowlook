using Cowlook.Contracts;
using Cowlook.Core.Credentials;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Access tokens of one account: how long one is used, and when the person is asked again (architecture/13, section 0).</summary>
public sealed class AccountTokenTests(CowlookServer server)
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly TestClock _clock = new();
    private readonly Provider _provider = new();

    [Fact]
    public async Task One_token_serves_everybody_until_shortly_before_its_end()
    {
        var (tokens, account) = await PrepareAsync();
        var all = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => tokens.FindAsync(account, CredentialUse.Mail, _token)));
        Assert.Equal(["access-1"], all.Select(credential => credential!.Password).Distinct());
        Assert.Equal("access-2", (await tokens.FindAsync(account, CredentialUse.Calendar, _token))!.Password);

        // Each renewal uses the refresh token of the one before.
        _clock.Advance(TimeSpan.FromMinutes(56));
        Assert.Equal("access-3", (await tokens.FindAsync(account, CredentialUse.Mail, _token))!.Password);
        Assert.Equal(["refresh-0", "refresh-1", "refresh-2"], _provider.Used);
    }

    [Fact]
    public async Task Three_fresh_tokens_in_a_row_have_to_be_refused()
    {
        var (tokens, account) = await PrepareAsync();
        Assert.Null(await RefuseAsync());
        Assert.Null(await RefuseAsync());

        // This one works for an hour. What was before does not count any more.
        await tokens.FindAsync(account, CredentialUse.Mail, _token);
        _clock.Advance(TimeSpan.FromMinutes(56));
        Assert.Null(await RefuseAsync());
        Assert.Null(await RefuseAsync());

        // Calendars have tokens of their own, which say nothing about the mail.
        Assert.Null(await tokens.DiscardAsync(account.Id, (await tokens.FindAsync(account, CredentialUse.Calendar, _token))!, _token));
        Assert.Equal("consent", await RefuseAsync());

        async Task<string?> RefuseAsync() => await tokens.DiscardAsync(account.Id, (await tokens.FindAsync(account, CredentialUse.Mail, _token))!, _token);
    }

    [Fact]
    public async Task A_disturbance_at_the_provider_ends_nothing_and_a_refusal_does()
    {
        var (tokens, account) = await PrepareAsync();
        _provider.Failure = new BackEndUnavailableException("down");
        await Assert.ThrowsAsync<BackEndUnavailableException>(() => tokens.FindAsync(account, CredentialUse.Mail, _token));
        Assert.Null((await FindAsync(account))!.RefusedAt);
        _provider.Failure = new CredentialRefusedException("invalid_grant");

        // Without the calendars the mail goes on.
        await Assert.ThrowsAsync<CredentialRefusedException>(() => tokens.FindAsync(account, CredentialUse.Calendar, _token));
        Assert.Null((await FindAsync(account))!.RefusedAt);
        Assert.Null(await tokens.FindAsync(account, CredentialUse.Mail, _token));
        Assert.NotNull((await FindAsync(account))!.RefusedAt);
    }

    private Task<AccountCredentialDto?> FindAsync(AccountDto account) => server.Services.InScopeAsync(new PrincipalScope(account.PrincipalId),
        services => services.GetRequiredService<IAccountCredentialRepository>().FindAsync(account.Scope, _token));

    private async Task<(AccountTokens Tokens, AccountDto Account)> PrepareAsync()
    {
        var user = await TestUser.SignInAsync(server);
        var protector = server.Services.GetRequiredService<AccountPasswordProtector>();

        // Of a server nobody works with, so that the engines leave it alone.
        var account = new AccountDto(AccountId.New(), user.Scope.PrincipalId, "elsewhere", "outlook", "me@outlook.example", "me@outlook.example", null, IsPrimary: false, CreatedAt: DateTimeOffset.UtcNow);
        await server.Services.InScopeAsync(user.Scope, async services =>
        {
            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
            services.GetRequiredService<IAccountRepository>().Add(account);
            services.GetRequiredService<IChangeScopeRepository>().Add(account.Scope);
            services.GetRequiredService<IAccountCredentialRepository>().Add(new(account.Scope, "consent", protector.Protect("refresh-0"), DateTimeOffset.UtcNow));
            await transaction.CommitAsync(_token);
            return true;
        });
        _provider.Clock = _clock;
        return (new(_provider, server.Services.GetRequiredService<IServiceScopeFactory>(), protector, _clock), account);
    }

    private sealed class Provider : IOAuthClient
    {
        private int _count;

        public TimeProvider Clock { get; set; } = TimeProvider.System;
        public Exception? Failure { get; set; }
        public List<string> Used { get; } = [];

        public Uri CreateAddress(string backEndId, string state, string challenge, string? address) => throw new NotSupportedException();

        public Task<OAuthGrant> RedeemAsync(string backEndId, string code, string verifier, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<OAuthGrant> RefreshAsync(string backEndId, string refreshToken, CredentialUse use, CancellationToken cancellationToken)
        {
            if (Failure is { } failure)
            {
                return Task.FromException<OAuthGrant>(failure);
            }

            Used.Add(refreshToken);
            _count++;
            return Task.FromResult(new OAuthGrant($"access-{_count}", Clock.GetUtcNow() + TimeSpan.FromHours(1), $"refresh-{_count}"));
        }
    }
}
