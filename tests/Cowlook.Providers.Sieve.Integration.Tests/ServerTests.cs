using System.Text;
using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Protocol;
using Cowlook.Providers.Sieve.Script;
using Cowlook.Providers.Sieve.Tests;
using Xunit;

namespace Cowlook.Providers.Sieve.Integration.Tests;

/// <summary>What every ManageSieve server has to do for cowlook, whatever filters surround it.</summary>
public abstract class ServerTests(MailServer server) : IAsyncLifetime
{
    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await server.PrepareAsync();

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Every_command_of_the_protocol_works()
    {
        await using var client = await server.LogInAsync();
        Assert.True(client.Capabilities.SupportsCheckScript);
        Assert.Subset(client.Capabilities.Extensions.ToHashSet(), SieveExtensions.All.ToHashSet());
        Assert.NotNull(client.Capabilities.MaxRedirects);
        Assert.Empty(await client.ListScriptsAsync(Token));
        Assert.True(await client.HaveSpaceAsync("cowlook", 1000, Token));

        // Bytes come back as they were sent, whatever they are.
        var content = "# Größe \"x\" {5}\r\n# \t tab\r\nkeep;\r\n"u8.ToArray();
        const string name = "übung \"1\" \\ {3+}";
        Assert.Equal(new SieveCheckResult(true, ""), await client.PutScriptAsync(name, content, Token));
        Assert.Equal(content, (await client.GetScriptAsync(name, Token)).ToArray());
        await client.SetActiveAsync(name, Token);
        Assert.Equal([new SieveScriptInfo(name, true)], await client.ListScriptsAsync(Token));
        Assert.Equal(ManageSieveError.Active, (await Assert.ThrowsAsync<ManageSieveException>(() => client.DeleteScriptAsync(name, Token))).Error);
        await client.RenameScriptAsync(name, "second", Token);
        await client.PutScriptAsync("third", content, Token);
        Assert.Equal(ManageSieveError.AlreadyExists,
            (await Assert.ThrowsAsync<ManageSieveException>(() => client.RenameScriptAsync("third", "second", Token))).Error);
        await client.SetActiveAsync("", Token);
        Assert.All(await client.ListScriptsAsync(Token), script => Assert.False(script.IsActive));
        await client.DeleteScriptAsync("second", Token);
        Assert.Equal(ManageSieveError.NonExistent, (await Assert.ThrowsAsync<ManageSieveException>(() => client.GetScriptAsync("second", Token))).Error);

        // A refused script changes nothing and names the line.
        var refused = await client.PutScriptAsync("third", "keep;\r\nfoo;\r\n"u8.ToArray(), Token);
        Assert.False(refused.IsAccepted);
        Assert.Contains("line 2: error", refused.Text, StringComparison.Ordinal);
        Assert.Equal(content, (await client.GetScriptAsync("third", Token)).ToArray());
        var warned = await client.CheckScriptAsync("require \"include\";\r\ninclude :personal \"missing\";\r\n"u8.ToArray(), Token);
        Assert.True(warned.IsAccepted);
        Assert.Contains("line 2: warning", warned.Text, StringComparison.Ordinal);
        await client.LogoutAsync();
    }

    [Fact]
    public async Task The_server_accepts_whatever_cowlook_generates()
    {
        var models = new RandomModels(seed: 5804);
        await using var client = await server.LogInAsync();
        for (var run = 0; run < 300; run++)
        {
            var script = SieveGenerator.Generate(models.Next());
            var result = await client.CheckScriptAsync(script.Content, Token);
            Assert.True(result.IsAccepted, result.Text + "\n" + Encoding.UTF8.GetString(script.Content));
            Assert.Equal("", result.Text);
            if (run % 20 == 0)
            {
                await client.PutScriptAsync("cowlook", script.Content, Token);
                Assert.True(ScriptReader.Read(await client.GetScriptAsync("cowlook", Token)).IsGenuine);
            }
        }

        await client.LogoutAsync();
    }

    [Fact]
    public async Task A_filter_lives_through_all_its_states()
    {
        const string old = "require [\"fileinto\"];\r\nif header :contains \"subject\" \"old\" { fileinto \"Archive\"; }\r\n";
        var context = Accounts.ContextOf(server);
        var provider = server.CreateProvider();
        var empty = await provider.ReadAsync(context, Token);
        Assert.Equal(FilterState.Empty, empty.State);

        await using (var client = await server.LogInAsync())
        {
            await client.PutScriptAsync("other", Encoding.UTF8.GetBytes(old), Token);
            await client.SetActiveAsync("other", Token);
            await client.LogoutAsync();
        }

        var foreign = await provider.ReadAsync(context, Token);
        Assert.Equal((FilterState.ForeignActive, old), (foreign.State, foreign.ActiveScript!.ToText()));
        var taken = await provider.ActivateAsync(new ActivationRequest(foreign.ActiveScript.Reference), context, Token);
        Assert.Equal((FilterState.Managed, true), (taken.State, taken.PreviousScript!.IsIncluded));
        var saved = await provider.ReplaceRulesAsync(
            new RuleSet([Accounts.Rule("Größe", new SubjectCondition(["x"]), new MoveToFolderAction(Accounts.Archive))], true), taken.Revision, context, Token);
        Assert.Equal("Archive", Assert.IsType<MoveToFolderAction>(Assert.Single(saved.Rules.Rules[0].Actions)).FolderPath);

        await using (var client = await server.LogInAsync())
        {
            await client.PutScriptAsync("cowlook", "keep;\r\n"u8.ToArray(), Token);
            await client.LogoutAsync();
        }

        var conflict = await Assert.ThrowsAsync<FilterException>(() => provider.ReplaceRulesAsync(RuleSet.Empty, saved.Revision, context, Token));
        Assert.Equal((FilterError.Conflict, FilterState.ModifiedExternally), (conflict.Error, conflict.Current!.State));
        var stored = new StoredScript(saved.CowlookScript!.Content, WrittenByCowlook: true);
        var restored = await provider.RestoreAsync(new(RestoreKind.LastVersion, stored), conflict.Current.Revision, context, Token);
        Assert.Equal(saved.Revision, restored.Revision);
        var released = await provider.ReleaseAsync(restored.Revision, context, Token);
        Assert.Equal((FilterState.ManagedInactive, "other", old), (released.State, released.ActiveScript!.Name, released.ActiveScript.ToText()));
        var again = await provider.ActivateAsync(new ActivationRequest(released.ActiveScript.Reference), context, Token);
        Assert.Equal((FilterState.Managed, saved.Revision), (again.State, again.Revision));
    }
}
