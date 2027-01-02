using System.Net;
using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Core.Dmarc;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Nobody reaches the rows of somebody else (architecture/06, section 10).</summary>
public sealed partial class IsolationTests(CowlookServer server)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    private sealed record Victim(TestUser User, AccountId Account, FolderId Folder, SessionId Session, MessageId Message, ThreadId Thread,
        DraftDto Draft, SendOperationDto Operation, IdentityDto Identity, SignatureDto Signature, GroupwareVictim Groupware)
    {
        public IEnumerable<Guid> Ids =>
            [User.Scope.PrincipalId.Value, Account.Value, Folder.Value, Session.Value, Message.Value, Thread.Value, Draft.Id, Operation.Id, Identity.Id, Signature.Id, .. Groupware.Ids];
    }

    private static StoredKeyDto PrivateKey { get; } = new(Guid.CreateVersion7(), "openpgp", "0123456789ABCDEF", "Private", ["private@example.org"], "Ed25519", null, Now, null, [1], [42], [2], false, Now);

    /// <summary>One attack per repository method. The first test fails when a method has none.</summary>
    private Dictionary<string, Func<IServiceProvider, PrincipalScope, Victim, Task<object?>>> Attacks => new(GroupwareAttacks)
    {
        ["ICategoryRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) =>
        {
            Assert.DoesNotContain(await services.GetRequiredService<ICategoryRepository>().ListAsync(scope, _token), category => category.Name == "Private");
            return null;
        },
        ["ICategoryRepository.ReplaceAsync(AccountScope)"] = (services, scope, victim) => TryCommitAsync(services, () => services.GetRequiredService<ICategoryRepository>().ReplaceAsync(
            new(scope.PrincipalId, victim.Account), [new("stolen", "stolen", "#000000")], _token)),
        ["ISnoozeRepository.DeleteAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => services.GetRequiredService<ISnoozeRepository>().DeleteAsync(
            new(scope.PrincipalId, victim.Account), victim.Draft.Id, _token)),
        ["ICleanUpRepository.ListAsync(AccountScope)"] = async (services, scope, victim) => await services.GetRequiredService<ICleanUpRepository>().ListAsync(new(scope.PrincipalId, victim.Account), _token),
        ["ICleanUpRepository.NoteRunAsync(AccountScope)"] = (services, scope, victim) => RunAsync(services.GetRequiredService<ICleanUpRepository>().NoteRunAsync(new(scope.PrincipalId, victim.Account), victim.Draft.Id, Now, 7, _token)),
        ["ICleanUpRepository.DeleteAsync(AccountScope)"] = (services, scope, victim) => RunAsync(services.GetRequiredService<ICleanUpRepository>().DeleteAsync(new(scope.PrincipalId, victim.Account), victim.Draft.Id, _token)),
        ["IDmarcRepository.FindMailboxAsync(AccountScope)"] = async (services, scope, victim) => await Dmarc(services).FindMailboxAsync(new(scope.PrincipalId, victim.Account), _token),
        ["IDmarcRepository.DeleteMailboxAsync(AccountScope)"] = (services, scope, victim) => RunAsync(Dmarc(services).DeleteMailboxAsync(new(scope.PrincipalId, victim.Account), _token)),
        ["IDmarcRepository.NoteMessageAsync(AccountScope)"] = (services, scope, victim) => RunAsync(Dmarc(services).NoteMessageAsync(new(scope.PrincipalId, victim.Account), victim.Message, 7, _token)),
        ["IDmarcRepository.NoteRunAsync(AccountScope)"] = (services, scope, victim) => RunAsync(Dmarc(services).NoteRunAsync(new(scope.PrincipalId, victim.Account), Now, _token)),
        ["IDmarcRepository.ListDomainsAsync(AccountScope)"] = async (services, scope, victim) =>
            (await Dmarc(services).ListDomainsAsync(new(scope.PrincipalId, victim.Account), DateTimeOffset.UnixEpoch, _token)).Keys.ToArray(),
        ["IDmarcRepository.ListReportsAsync(AccountScope)"] = async (services, scope, victim) =>
            await Dmarc(services).ListReportsAsync(new(scope.PrincipalId, victim.Account), PrivateReport.Policy.Domain, DateTimeOffset.UnixEpoch, _token),
        ["IDmarcRepository.ListRowsAsync(AccountScope)"] = async (services, scope, victim) =>
            await Dmarc(services).ListRowsAsync(new(scope.PrincipalId, victim.Account), PrivateReport.Policy.Domain, DateTimeOffset.UnixEpoch, _token),
        ["IDmarcRepository.CountReportsAsync(AccountScope)"] = async (services, scope, victim) =>
        {
            Assert.Equal(0, await Dmarc(services).CountReportsAsync(new(scope.PrincipalId, victim.Account), _token));
            return null;
        },
        ["IPushTargetRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) => await services.GetRequiredService<IPushTargetRepository>().ListAsync(scope, _token),
        ["IPushTargetRepository.PutAsync(PrincipalScope)"] = async (services, scope, victim) =>
        {
            Assert.False(await services.GetRequiredService<IPushTargetRepository>().PutAsync(scope, PushTargetOf(victim.Session, scope.PrincipalId), _token));
            return null;
        },
        ["IPushTargetRepository.DeleteAsync(PrincipalScope)"] = (services, scope, victim) =>
            RunAsync(services.GetRequiredService<IPushTargetRepository>().DeleteAsync(scope, victim.Session, _token)),
        ["IPrincipalRepository.GetAsync(PrincipalScope)"] = async (services, scope, _) =>
            await services.GetRequiredService<IPrincipalRepository>().GetAsync(scope, _token),
        ["IPrincipalRepository.RecordSignInAsync(PrincipalScope)"] = (services, scope, _) =>
            RunAsync(services.GetRequiredService<IPrincipalRepository>().RecordSignInAsync(scope, Now, _token)),
        ["IPrincipalRepository.DeleteAsync(PrincipalScope)"] = (services, scope, _) =>
            RunAsync(services.GetRequiredService<IPrincipalRepository>().DeleteAsync(scope, _token)),
        ["IAppPasswordRepository.FindAsync(AccountScope)"] = async (services, scope, victim) =>
            await services.GetRequiredService<IAppPasswordRepository>().FindAsync(new(scope.PrincipalId, victim.Account), _token),
        ["IAppPasswordRepository.DeleteAsync(AccountScope)"] = async (services, scope, victim) =>
            await services.GetRequiredService<IAppPasswordRepository>().DeleteAsync(
                new(scope.PrincipalId, victim.Account), $"development-{victim.User.Address}", _token),
        ["IAppPasswordRepository.WithdrawAsync(PrincipalScope)"] = (services, scope, _) =>
            RunAsync(services.GetRequiredService<IAppPasswordRepository>().WithdrawAsync(scope, atOnce: true, _token)),
        ["IAccountCredentialRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) =>
            await services.GetRequiredService<IAccountCredentialRepository>().ListAsync(scope, _token),
        ["IAccountCredentialRepository.FindAsync(AccountScope)"] = async (services, scope, victim) =>
            await services.GetRequiredService<IAccountCredentialRepository>().FindAsync(new(scope.PrincipalId, victim.Account), _token),
        ["IAccountCredentialRepository.ReplaceSecretAsync(AccountScope)"] = async (services, scope, victim) =>
            await services.GetRequiredService<IAccountCredentialRepository>().ReplaceSecretAsync(new(scope.PrincipalId, victim.Account), "entered-victim", [1], _token),
        ["IAccountCredentialRepository.DeleteAsync(AccountScope)"] = (services, scope, victim) =>
            RunAsync(services.GetRequiredService<IAccountCredentialRepository>().DeleteAsync(new(scope.PrincipalId, victim.Account), _token)),
        ["IAccountCredentialRepository.NoteRefusedAsync(AccountScope)"] = async (services, scope, victim) =>
            await services.GetRequiredService<IAccountCredentialRepository>().NoteRefusedAsync(new(scope.PrincipalId, victim.Account), "entered-victim", Now, _token),
        ["IAccountRepository.DeleteAsync(AccountScope)"] = (services, scope, victim) =>
            RunAsync(services.GetRequiredService<IAccountRepository>().DeleteAsync(new(scope.PrincipalId, victim.Account), _token)),
        ["IAccountRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) =>
            await services.GetRequiredService<IAccountRepository>().ListAsync(scope, _token),
        ["IFolderRepository.ListAsync(PrincipalScope)"] = async (services, scope, victim) =>
            await services.GetRequiredService<IFolderRepository>().ListAsync(scope, [victim.Account], _token),
        ["IFolderRepository.FindAsync(PrincipalScope)"] = async (services, scope, victim) =>
            await services.GetRequiredService<IFolderRepository>().FindAsync(scope, victim.Folder, _token),
        ["IFolderRepository.UpdateCountsAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () =>
            services.GetRequiredService<IFolderRepository>().UpdateCountsAsync(new(scope.PrincipalId, victim.Account), victim.Folder, 666, 666, 666, _token)),
        ["IFolderRepository.RenameAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () =>
            services.GetRequiredService<IFolderRepository>().RenameAsync(new(scope.PrincipalId, victim.Account), "INBOX", "Stolen", '/', _token)),
        ["IFolderRepository.SetOrderAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () =>
            services.GetRequiredService<IFolderRepository>().SetOrderAsync(new(scope.PrincipalId, victim.Account), [victim.Folder], isByHand: true, 666, _token)),
        ["IFolderRepository.ReplaceAllAsync(AccountScope)"] = async (services, scope, victim) =>
        {
            // Adding folders to a foreign account breaks at the database, removing them finds none.
            await CommitAsync(services, () => services.GetRequiredService<IFolderRepository>().ReplaceAllAsync(new(scope.PrincipalId, victim.Account), [], 666, Now, _token));
            return null;
        },
        ["IMessageRepository.CountAsync(PrincipalScope)"] = async (services, scope, victim) =>
        {
            Assert.Equal(0, await Messages(services).CountAsync(scope, [victim.Folder], new(), _token));
            return null;
        },
        ["IMessageRepository.ListPlacesAsync(PrincipalScope)"] = async (services, scope, victim) =>
            await Messages(services).ListPlacesAsync(scope, [victim.Folder], new(), MessageSortKey.ReceivedAt, _token),
        ["IMessageRepository.ListAsync(PrincipalScope)"] = async (services, scope, victim) => await Messages(services).ListAsync(scope, [victim.Message], _token),
        ["IMessageRepository.ListThreadMembersAsync(PrincipalScope)"] = async (services, scope, victim) =>
            await Messages(services).ListThreadMembersAsync(scope, [victim.Thread], _token),
        ["IMessageRepository.FindDetailAsync(PrincipalScope)"] = async (services, scope, victim) => await Messages(services).FindDetailAsync(scope, victim.Message, _token),
        ["IMessageRepository.ListFactsAsync(PrincipalScope)"] = async (services, scope, victim) => await Messages(services).ListFactsAsync(scope, victim.Folder, _token),
        ["IMessageRepository.ListTargetsAsync(PrincipalScope)"] = async (services, scope, victim) => await Messages(services).ListTargetsAsync(scope, [victim.Message], _token),
        ["IMessageRepository.FindByUidAsync(AccountScope)"] = async (services, scope, victim) =>
            (await Messages(services).FindByUidAsync(new(scope.PrincipalId, victim.Account), victim.Folder, [1], _token)).Values.ToArray(),
        ["IMessageRepository.ListNewslettersAsync(AccountScope)"] = async (services, scope, victim) => await Messages(services).ListNewslettersAsync(new(scope.PrincipalId, victim.Account), 10, _token),
        ["IMessageRepository.ListSentAboutAsync(AccountScope)"] = async (services, scope, victim) =>
            await Messages(services).ListSentAboutAsync(new(scope.PrincipalId, victim.Account), "first@example.org", DateTimeOffset.UnixEpoch, _token),
        ["IMessageRepository.ListAddressedToAsync(AccountScope)"] = async (services, scope, victim) =>
            (await Messages(services).ListAddressedToAsync(new(scope.PrincipalId, victim.Account), "me@example.test", after: null, 10, _token)).Messages,
        ["IMessageRepository.ListSizesAsync(AccountScope)"] = async (services, scope, victim) =>
        {
            Assert.Empty(await Messages(services).ListSizesAsync(new(scope.PrincipalId, victim.Account), _token));
            return null;
        },
        ["IMessageRepository.ListMarksAsync(AccountScope)"] = async (services, scope, victim) =>
        {
            Assert.Empty(await Messages(services).ListMarksAsync(new(scope.PrincipalId, victim.Account), victim.Folder, _token));
            return null;
        },
        ["IMessageRepository.ListWithoutPreviewAsync(AccountScope)"] = async (services, scope, victim) =>
            await Messages(services).ListWithoutPreviewAsync(new(scope.PrincipalId, victim.Account), victim.Folder, [victim.Message], _token),
        ["IMessageRepository.ApplyAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Messages(services).ApplyAsync(
            new(scope.PrincipalId, victim.Account), victim.Folder, new(new(1, 1, 1, 1), IsReset: true, [], [], [1], 0), "", null, 666, _token)),
        ["IMessageRepository.ChangeMarksAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Messages(services).ChangeMarksAsync(
            new(scope.PrincipalId, victim.Account), victim.Folder, [1], new(IsFlagged: true), 666, _token)),
        ["IMessageRepository.RelocateAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Messages(services).RelocateAsync(
            new(scope.PrincipalId, victim.Account), victim.Folder, victim.Folder, new Dictionary<long, long> { [1] = 666 }, 666, _token)),
        ["IMessageRepository.RemoveAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Messages(services).RemoveAsync(
            new(scope.PrincipalId, victim.Account), victim.Folder, [1], 666, _token)),
        ["IMessageRepository.SetPreviewsAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Messages(services).SetPreviewsAsync(
            new(scope.PrincipalId, victim.Account), victim.Folder, new Dictionary<long, string> { [1] = "stolen" }, 666, _token)),
        ["IKeyRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) => await services.GetRequiredService<IKeyRepository>().ListAsync(scope, _token),
        ["IKeyRepository.FindByKeyIdAsync(PrincipalScope)"] = async (services, scope, _) => await services.GetRequiredService<IKeyRepository>().FindByKeyIdAsync(scope, PrivateKey.KeyIds[0], _token),
        ["IKeyRepository.PutAsync(PrincipalScope)"] = (services, scope, _) => TryCommitAsync(services, () => services.GetRequiredService<IKeyRepository>().PutAsync(
            scope, PrivateKey with { Id = Guid.CreateVersion7(), Name = "stolen" }, _token)),
        ["IKeyRepository.DeleteAsync(PrincipalScope)"] = (services, scope, _) => RunAsync(services.GetRequiredService<IKeyRepository>().DeleteAsync(scope, PrivateKey.Id, _token)),
        ["ISignaturePictureRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) => await Pictures(services).ListAsync(scope, _token),
        ["ISignaturePictureRepository.FindAsync(PrincipalScope)"] = async (services, scope, _) => await Pictures(services).FindAsync(scope, PrivatePicture.Id, _token),
        ["ITrustedSenderRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) =>
        {
            Assert.DoesNotContain("friend@example.org", await services.GetRequiredService<ITrustedSenderRepository>().ListAsync(scope, _token));
            return null;
        },
        ["ITrustedSenderRepository.ContainsAsync(PrincipalScope)"] = async (services, scope, _) =>
        {
            Assert.False(await services.GetRequiredService<ITrustedSenderRepository>().ContainsAsync(scope, "friend@example.org", _token));
            return null;
        },
        ["ITrustedSenderRepository.PutAsync(PrincipalScope)"] = async (services, scope, _) =>
        {
            // Without a commit it would only be staged. A row for somebody else is a mistake of the caller, which no filter can see.
            await services.GetRequiredService<ITrustedSenderRepository>().PutAsync(scope, "stolen@example.org", Now, _token);
            return null;
        },
        ["ITrustedSenderRepository.DeleteAsync(PrincipalScope)"] = (services, scope, _) =>
            RunAsync(services.GetRequiredService<ITrustedSenderRepository>().DeleteAsync(scope, "friend@example.org", _token)),
        ["ITrustedSenderRepository.DeleteAllAsync(PrincipalScope)"] = (services, scope, _) => RunAsync(services.GetRequiredService<ITrustedSenderRepository>().DeleteAllAsync(scope, _token)),
        ["IRuleVersionRepository.FindAsync(AccountScope)"] = async (services, scope, victim) =>
        {
            Assert.Null(await services.GetRequiredService<IRuleVersionRepository>().FindAsync(new(scope.PrincipalId, victim.Account), _token));
            return null;
        },
        ["IRuleVersionRepository.PutAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () =>
            services.GetRequiredService<IRuleVersionRepository>().PutAsync(new(scope.PrincipalId, victim.Account), RuleVersionDto.None, Now, _token)),
        ["ISettingsRepository.GetAsync(PrincipalScope)"] = async (services, scope, _) =>
            await services.GetRequiredService<ISettingsRepository>().GetAsync(scope, _token),
        ["ISettingsRepository.ReplaceAsync(PrincipalScope)"] = (services, scope, _) => CommitAsync(services, () =>
            services.GetRequiredService<ISettingsRepository>().ReplaceAsync(
                scope, new(666, new Dictionary<string, string> { ["stolen"] = "yes" }), Now, _token)),
        ["ISessionRepository.ListActiveAsync(PrincipalScope)"] = async (services, scope, _) =>
            await services.GetRequiredService<ISessionRepository>().ListActiveAsync(scope, _token),
        ["ISessionRepository.RecordActivityAsync(PrincipalScope)"] = (services, scope, victim) =>
            RunAsync(services.GetRequiredService<ISessionRepository>().RecordActivityAsync(scope, victim.Session, Now.AddDays(1), _token)),
        ["ISessionRepository.EndAsync(PrincipalScope)"] = (services, scope, victim) =>
            RunAsync(services.GetRequiredService<ISessionRepository>().EndAsync(scope, victim.Session, "stolen", Now, _token)),
        ["ISessionRepository.EndAllAsync(PrincipalScope)"] = (services, scope, _) =>
            RunAsync(services.GetRequiredService<ISessionRepository>().EndAllAsync(scope, "stolen", Now, _token)),
        ["IChangeScopeRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) =>
            await services.GetRequiredService<IChangeScopeRepository>().ListAsync(scope, _token),
        ["IChangeScopeRepository.AdvanceAsync(PrincipalScope)"] = (services, scope, _) => CommitAsync(services, () =>
            services.GetRequiredService<IChangeScopeRepository>().AdvanceAsync(scope, "stolen", _token)),
        ["IChangeScopeRepository.AdvanceAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () =>
            services.GetRequiredService<IChangeScopeRepository>().AdvanceAsync(
                new AccountScope(scope.PrincipalId, victim.Account), "stolen", _token)),
        ["IDraftRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) => await Drafts(services).ListAsync(scope, _token),
        ["IDraftRepository.FindAsync(PrincipalScope)"] = async (services, scope, victim) => await Drafts(services).FindAsync(scope, victim.Draft.Id, _token),
        ["IDraftRepository.UpdateAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Drafts(services).UpdateAsync(
            new(scope.PrincipalId, victim.Account), victim.Draft with { Subject = "stolen" }, victim.Draft.Revision, expectedLock: null, 666, _token)),
        ["IDraftRepository.SetCopyAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Drafts(services).SetCopyAsync(
            new(scope.PrincipalId, victim.Account), victim.Draft.Id, new("stolen", 1, 1, 1), 666, _token)),
        ["IDraftRepository.DeleteAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Drafts(services).DeleteAsync(
            new(scope.PrincipalId, victim.Account), victim.Draft.Id, _token)),
        ["IDraftRepository.DeleteAttachmentAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Drafts(services).DeleteAttachmentAsync(
            new(scope.PrincipalId, victim.Account), victim.Draft.Id, victim.Draft.Attachments[0].Id, _token)),
        ["IDraftRepository.DeleteByCopyAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Drafts(services).DeleteByCopyAsync(
            new(scope.PrincipalId, victim.Account), victim.Draft.Copy!.Path, [victim.Draft.Copy.Uid], _token)),
        ["IOutboxRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) => await Outbox(services).ListAsync(scope, DateTimeOffset.MinValue, _token),
        ["IOutboxRepository.FindAsync(PrincipalScope)"] = async (services, scope, victim) => await Outbox(services).FindAsync(scope, victim.Operation.Id, _token),
        ["IOutboxRepository.ListHeldAsync(PrincipalScope)"] = async (services, scope, victim) => await Outbox(services).ListHeldAsync(scope, victim.Operation.Id, _token),
        ["IOutboxRepository.UpdateAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Outbox(services).UpdateAsync(
            new(scope.PrincipalId, victim.Account), victim.Operation with { State = SendStates.Scheduled }, [victim.Operation.State], _token)),
        ["IOutboxRepository.BringForwardAsync(PrincipalScope)"] = (services, scope, _) => RunAsync(Outbox(services).BringForwardAsync(scope, Now, _token)),
        ["IRetentionRepository.PurgeCacheAsync(AccountScope)"] = (services, scope, victim) =>
            RunAsync(services.GetRequiredService<IRetentionRepository>().PurgeCacheAsync(new(scope.PrincipalId, victim.Account), _token)),
        ["IIdentityRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) => await Identities(services).ListAsync(scope, _token),
        ["IIdentityRepository.PutAsync(AccountScope)"] = (services, scope, victim) => TryCommitAsync(services, () => Identities(services).PutAsync(
            new(scope.PrincipalId, victim.Account), victim.Identity with { DisplayName = "stolen" }, _token)),
        ["IIdentityRepository.DeleteAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Identities(services).DeleteAsync(
            new(scope.PrincipalId, victim.Account), victim.Identity.Id, _token)),
        ["IIdentityRepository.ListSignaturesAsync(PrincipalScope)"] = async (services, scope, _) => await Identities(services).ListSignaturesAsync(scope, _token),
        ["IIdentityRepository.PutSignatureAsync(AccountScope)"] = (services, scope, victim) => TryCommitAsync(services, () => Identities(services).PutSignatureAsync(
            new(scope.PrincipalId, victim.Account), victim.Signature with { Html = "stolen" }, _token)),
        ["IIdentityRepository.DeleteSignatureAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () => Identities(services).DeleteSignatureAsync(
            new(scope.PrincipalId, victim.Account), victim.Signature.Id, _token)),
        ["IPeopleRepository.FindAsync(PrincipalScope)"] = async (services, scope, _) =>
        {
            Assert.DoesNotContain(await People(services).FindAsync(scope, "secret", 10, _token), person => person.Address == "secret@example.org");
            return null;
        },
        ["IPeopleRepository.NoteUsedAsync(PrincipalScope)"] = (services, scope, _) => TryCommitAsync(services, () => People(services).NoteUsedAsync(
            scope, [new("stolen", "secret@example.org")], Now, _token)),
        ["IPeopleRepository.ForgetAsync(PrincipalScope)"] = (services, scope, _) => TryCommitAsync(services, () => People(services).ForgetAsync(scope, "secret@example.org", _token))
    };

    [Fact]
    public void Every_scoped_repository_method_has_an_attack()
    {
        var methods = typeof(IUnitOfWork).Assembly.GetExportedTypes()
            .Where(type => type.IsInterface && type.Name.EndsWith("Repository", StringComparison.Ordinal))
            .SelectMany(type => type.GetMethods().Select(method => (type, method, scope: method.GetParameters().FirstOrDefault()?.ParameterType)))
            .Where(entry => !entry.method.Name.StartsWith("Add", StringComparison.Ordinal) && (entry.scope == typeof(PrincipalScope) || entry.scope == typeof(AccountScope)))
            .Select(entry => $"{entry.type.Name}.{entry.method.Name}({entry.scope!.Name})");
        Assert.Equal(methods.Order(StringComparer.Ordinal), Attacks.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task No_repository_method_reads_or_changes_the_rows_of_somebody_else()
    {
        var victim = await CreateVictimAsync();

        // The round of every minute takes note of what the victim was given. It would look like the work of an attack.
        await victim.User.SynchronizeCalendarsAsync(server);
        var before = await SnapshotAsync(victim.User.Scope);
        var attacks = Attacks;
        var attackers = new List<TestUser>();
        foreach (var group in attacks.Chunk(10))
        {
            // More at once than the mail server takes connections would only make it refuse some.
            attackers.AddRange(await Task.WhenAll(group.Select(_ => TestUser.SignInAsync(server))));
        }

        foreach (var ((name, attack), attacker) in attacks.Zip(attackers))
        {

            // Once with the scope of the victim, once with the attacker's own scope and the ids of the victim.
            foreach (var claimed in new[] { victim.User.Scope, attacker.Scope })
            {
                var result = await server.Services.InScopeAsync(attacker.Scope, async services =>
                {
                    try
                    {
                        return await attack(services, claimed, victim);
                    }
                    catch (ResourceNotFoundException)
                    {
                        return null;
                    }
                });
                var json = JsonSerializer.Serialize(result);
                Assert.All(victim.Ids, id => Assert.False(json.Contains(id.ToString(), StringComparison.Ordinal), $"{name} returned {json}"));
                var after = await SnapshotAsync(victim.User.Scope);
                Assert.True(before == after, $"{name} changed the rows of somebody else: {Difference(before, after)}");
            }
        }
    }

    [Fact]
    public async Task A_query_without_a_scope_sees_no_rows_and_with_a_scope_only_those_of_its_principal()
    {
        var user = await TestUser.SignInAsync(server);
        var unscoped = await server.Services.InScopeAsync(null, CountRowsAsync);
        Assert.All(unscoped, count => Assert.Equal(0, count));
        var scoped = await server.Services.InScopeAsync(user.Scope, CountRowsAsync);
        Assert.Equal([1, 1, 2, 1, 6, 6, 1], scoped);
    }

    [Fact]
    public async Task A_job_sees_the_account_it_names_and_no_other_account_of_the_same_person()
    {
        var victim = await CreateVictimAsync();
        var first = new AccountScope(victim.User.Scope.PrincipalId, victim.Account);
        var second = await LinkSecondAccountAsync(victim.User.Scope);

        await server.Services.InScopeAsync(null, async services =>
        {
            var dataScope = services.GetRequiredService<DataScope>();
            dataScope.Bind(new SystemScope(first));
            var counts = await CountRowsAsync(services);
            Assert.Equal([1, 1, 2, 1, 6, 6, 1], counts);
            Assert.Empty(await services.GetRequiredService<IFolderRepository>().ListAsync(victim.User.Scope, [second.AccountId], _token));

            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
            var changes = services.GetRequiredService<IChangeScopeRepository>();
            Assert.True(await changes.AdvanceAsync(first, StateTypes.Folder, _token) > 0);
            await Assert.ThrowsAsync<ResourceNotFoundException>(() => changes.AdvanceAsync(second, StateTypes.Folder, _token));
            Assert.Throws<InvalidOperationException>(() => dataScope.Bind(victim.User.Scope));
        });

        // The signed-in person sees both.
        var all = await server.Services.InScopeAsync(victim.User.Scope, CountRowsAsync);
        Assert.Equal([1, 2, 3, 1, 7, 7, 1], all);
    }

    [Fact]
    public async Task A_statement_without_an_owner_fails_the_suite()
    {
        await server.Services.InScopeAsync(null, async services =>
        {
            var database = services.GetRequiredService<CowlookDbContext>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => database.Folders.IgnoreQueryFilters().CountAsync(_token));
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => database.Sessions.IgnoreQueryFilters().ExecuteDeleteAsync(_token));
        });
    }

    [Theory]
    [InlineData("SELECT f.name FROM cache.folder AS f WHERE f.id = @id", "folder")]
    [InlineData("SELECT f.name FROM cache.folder AS f JOIN core.container AS c ON f.account_id = c.account_id", "any table")]
    [InlineData("UPDATE core.user_settings SET schema_version = 2", "user_settings")]
    [InlineData("DELETE FROM auth.session AS s WHERE s.ended_at < @now", "session")]
    [InlineData("INSERT INTO core.account (id, address) VALUES (@a, @b)", "account")]
    [InlineData("INSERT INTO core.account (id, principal_id) VALUES (@a, @b);\nUPDATE core.principal SET subject = @c", "principal")]
    [InlineData("SELECT f.name FROM cache.folder AS f WHERE f.account_id = ANY (@ids)", null)]
    [InlineData("UPDATE core.principal SET subject = @c WHERE id = @d", null)]
    [InlineData("-- unscoped: a reason\n\nSELECT s.id FROM auth.session AS s", null)]
    [InlineData("CREATE TABLE core.thing (id uuid REFERENCES core.principal (id))", null)]
    public void The_statement_check_recognises_a_missing_owner(string sql, string? table) =>
        Assert.Equal(table, OwnerConditionInterceptor.FindViolation(sql));

    private async Task<Victim> CreateVictimAsync()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("Private"));
        var groupware = await FillCalendarsAsync(user);
        return await server.Services.InScopeAsync(user.Scope, async services =>
        {
            var account = Assert.Single(await services.GetRequiredService<IAccountRepository>().ListAsync(user.Scope, _token));
            var folders = await services.GetRequiredService<IFolderRepository>().ListAsync(user.Scope, [account.Id], _token);
            var session = Assert.Single(await services.GetRequiredService<ISessionRepository>().ListActiveAsync(user.Scope, _token));
            var draft = new DraftDto(Guid.CreateVersion7(), account.Id, "new", null, null, [], new(null, user.Address), [new("Ann", "ann@example.org")], [], [], "Private", "<p>Private</p>",
                0, Revision: 2, LockedBy: null, new("Drafts", 1, 999, 2), Now, Now, [new(Guid.CreateVersion7(), "secret.txt", "text/plain", 5, null)]);
            var operation = new SendOperationDto(Guid.CreateVersion7(), account.Id, draft.Id, SendStates.Failed, null, user.Address, "Private", ["ann@example.org"], "a@b", Now, Now, null, 1,
                null, null, null, null, [], Now, Now);
            var identity = new IdentityDto(Guid.CreateVersion7(), account.Id, "alias@example.test", "Alias", null, "user", IsDefault: false, null, null, null);
            var signature = new SignatureDto(Guid.CreateVersion7(), account.Id, "Private", "<p>Private</p>");
            await using (var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token))
            {
                Drafts(services).Add(account.Scope, draft, change: 1);
                Outbox(services).Add(account.Scope, operation);
                Outbox(services).Add(account.Scope, operation with { Id = Guid.CreateVersion7(), State = SendStates.Scheduled, FinishedAt = null, PartOf = operation.Id });
                await services.GetRequiredService<ICategoryRepository>().ReplaceAsync(account.Scope, [new("private", "Private", "#000000")], _token);
                await services.GetRequiredService<ICleanUpRepository>().PutAsync(new(draft.Id, account.Scope, folders[0].Id, CleanUpKinds.Older, "private@example.org", 10, Now, LastRunAt: Now.AddYears(100)), _token);
                await Dmarc(services).PutMailboxAsync(new(account.Scope, "dmarc@example.org", "keep", Now, LastRunAt: Now.AddYears(100)), _token);
                Assert.True(await Dmarc(services).AddReportAsync(account.Scope, PrivateReport, isVerified: true, Now, _token));
                await services.GetRequiredService<ISnoozeRepository>().PutAsync(new(draft.Id, account.Scope, "private@example.org", "INBOX", Now.AddDays(300)), _token);
                await Identities(services).PutAsync(account.Scope, identity, _token);
                await Identities(services).PutSignatureAsync(account.Scope, signature, _token);
                await People(services).NoteUsedAsync(user.Scope, [new("Secret", "secret@example.org")], Now, _token);
                await services.GetRequiredService<ITrustedSenderRepository>().PutAsync(user.Scope, "friend@example.org", Now, _token);
                await services.GetRequiredService<IKeyRepository>().PutAsync(user.Scope, PrivateKey, _token);
                await Pictures(services).AddAsync(user.Scope, PrivatePicture, _token);
                Assert.True(await services.GetRequiredService<IPushTargetRepository>().PutAsync(user.Scope, PushTargetOf(session.Id, user.Scope.PrincipalId), _token));
                services.GetRequiredService<IAccountCredentialRepository>().Add(new(account.Scope, "entered-victim", [42], Now));
                await services.GetRequiredService<IRuleVersionRepository>().PutAsync(
                    account.Scope, new("sha256:1", null, null, []), Now, _token);
                await transaction.CommitAsync(_token);
            }

            var message = Assert.Single(await services.GetRequiredService<CowlookDbContext>().Messages.ToListAsync(_token));
            return new Victim(user, account.Id, folders[0].Id, session.Id, new(message.Id), new(message.ThreadId), draft, operation, identity, signature, groupware);
        });
    }

    private static readonly SignaturePictureDto PrivatePicture = new(Guid.CreateVersion7(), "image/png", [1], Now);

    private static readonly DmarcReport PrivateReport = new("Private", "1", DateTimeOffset.UnixEpoch.AddYears(50), DateTimeOffset.UnixEpoch.AddYears(50).AddDays(1), new("private.example", "none"),
        [new(IPAddress.Loopback, 1, "none", IsDkimAligned: false, IsSpfAligned: false, "private.example")]);

    private static IDmarcRepository Dmarc(IServiceProvider services) => services.GetRequiredService<IDmarcRepository>();

    private static ISignaturePictureRepository Pictures(IServiceProvider services) => services.GetRequiredService<ISignaturePictureRepository>();

    private static PushTargetDto PushTargetOf(SessionId session, PrincipalId person) => new(session, person, "https://web.push.apple.com/private", [4], [42], "UTC", "en", true);

    private Task<AccountScope> LinkSecondAccountAsync(PrincipalScope scope) => server.Services.InScopeAsync(scope, async services =>
    {
        await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
        var account = new AccountDto(AccountId.New(), scope.PrincipalId, "other", "imap", "me", "me@other.test", null, IsPrimary: false, Now);
        services.GetRequiredService<IAccountRepository>().Add(account);
        services.GetRequiredService<IChangeScopeRepository>().Add(account.Scope);
        await transaction.CommitAsync(_token);
        await using var second = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
        await services.GetRequiredService<IFolderRepository>().ReplaceAllAsync(
            account.Scope, [new("INBOX", "Inbox", null, "inbox", IsSelectable: true, IsShared: false, Total: 1, Unread: 1, SortOrder: 0)], change: 1, Now, _token);
        await second.CommitAsync(_token);
        return account.Scope;
    });

    private async Task<int[]> CountRowsAsync(IServiceProvider services)
    {
        // Deliberately without any condition: this is the mistake the filters have to catch.
        var database = services.GetRequiredService<CowlookDbContext>();
        return
        [
            await database.Principals.CountAsync(_token), await database.Accounts.CountAsync(_token),
            await database.ChangeScopes.CountAsync(_token), await database.UserSettings.CountAsync(_token),
            await database.Containers.CountAsync(row => row.Kind == "mailFolder", _token), await database.Folders.CountAsync(_token),
            await database.Sessions.CountAsync(_token)
        ];
    }

    private Task<string> SnapshotAsync(PrincipalScope scope) => server.Services.InScopeAsync(scope, async services =>
    {
        var database = services.GetRequiredService<CowlookDbContext>();
        return JsonSerializer.Serialize(new object[]
        {
            await database.Principals.AsNoTracking().ToListAsync(_token),
            await database.Accounts.AsNoTracking().ToListAsync(_token),
            await database.ChangeScopes.AsNoTracking().OrderBy(row => row.ScopeId).ToListAsync(_token),
            await database.UserSettings.AsNoTracking().ToListAsync(_token),
            await database.Folders.AsNoTracking().OrderBy(row => row.Id).ToListAsync(_token),
            await database.Sessions.AsNoTracking().ToListAsync(_token),
            await database.AppPasswords.AsNoTracking().ToListAsync(_token),
            await database.AccountCredentials.AsNoTracking().ToListAsync(_token),
            await database.TrustedSenders.AsNoTracking().ToListAsync(_token),
            await database.Keys.AsNoTracking().ToListAsync(_token),
            await database.RuleVersions.AsNoTracking().ToListAsync(_token),
            await database.Containers.AsNoTracking().OrderBy(row => row.Id).ToListAsync(_token),
            await database.Messages.AsNoTracking().OrderBy(row => row.Id).ToListAsync(_token),
            await database.MessageDetails.AsNoTracking().OrderBy(row => row.MessageId).ToListAsync(_token),
            await database.ThreadRefs.AsNoTracking().OrderBy(row => row.RefKey).ToListAsync(_token),
            await database.Drafts.AsNoTracking().ToListAsync(_token),
            await database.DraftAttachments.AsNoTracking().ToListAsync(_token),
            await database.SendOperations.AsNoTracking().ToListAsync(_token),
            await database.Identities.AsNoTracking().ToListAsync(_token),
            await database.Signatures.AsNoTracking().ToListAsync(_token),
            await database.People.AsNoTracking().ToListAsync(_token),
            await database.Categories.AsNoTracking().ToListAsync(_token),
            await database.Snoozes.AsNoTracking().ToListAsync(_token),
            await database.PushTargets.AsNoTracking().ToListAsync(_token),
            await database.DmarcMailboxes.AsNoTracking().ToListAsync(_token),
            await database.DmarcReports.AsNoTracking().Select(row => new { row.Id, Rows = row.Rows.Count }).ToListAsync(_token),
            await SnapshotCalendarsAsync(database)
        });
    });

    private static string Difference(string before, string after)
    {
        var start = Math.Max(0, before.Zip(after).TakeWhile(pair => pair.First == pair.Second).Count() - 200);
        return $"{before[start..Math.Min(before.Length, start + 400)]} became {after[start..Math.Min(after.Length, start + 400)]}";
    }

    private static IDraftRepository Drafts(IServiceProvider services) => services.GetRequiredService<IDraftRepository>();

    private static IOutboxRepository Outbox(IServiceProvider services) => services.GetRequiredService<IOutboxRepository>();

    private static IIdentityRepository Identities(IServiceProvider services) => services.GetRequiredService<IIdentityRepository>();

    private static IPeopleRepository People(IServiceProvider services) => services.GetRequiredService<IPeopleRepository>();

    /// <summary>For a method that adds what does not exist: the store itself refuses rows for the account of somebody else.</summary>
    private async Task<object?> TryCommitAsync(IServiceProvider services, Func<Task> command)
    {
        try
        {
            return await CommitAsync(services, command);
        }
        catch (Exception exception) when (exception is DbUpdateException or Npgsql.PostgresException)
        {
            return null;
        }
    }

    private static IMessageRepository Messages(IServiceProvider services) => services.GetRequiredService<IMessageRepository>();

    private static async Task<object?> RunAsync(Task command)
    {
        await command;
        return null;
    }

    private async Task<object?> CommitAsync(IServiceProvider services, Func<Task> command)
    {
        await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
        await command();
        await transaction.CommitAsync(_token);
        return null;
    }
}
