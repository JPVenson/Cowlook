using System.Diagnostics;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;

namespace Cowlook.Providers.Sieve.Integration.Tests;

/// <summary>Looks into a mailbox and removes what a test left there.</summary>
internal sealed class Mailbox : IAsyncDisposable
{
    private readonly ImapClient _client = new();

    public static async Task<Mailbox> OpenAsync(MailServer server, string address)
    {
        // Dovecot starts no processes for a while when the clock of the machine steps back, and then drops whoever signs in.
        for (var attempt = 1; ; attempt++)
        {
            var mailbox = new Mailbox();
            try
            {
                await server.ConnectImapAsync(mailbox._client);
                await mailbox._client.AuthenticateAsync(address, server.Password);
                return mailbox;
            }
            catch (Exception exception) when (attempt < 5 && exception is ImapProtocolException or IOException)
            {
                mailbox._client.Dispose();
                await Task.Delay(500);
            }
        }
    }

    public async Task<IMailFolder> CreateFolderAsync(string path)
    {
        var parent = await _client.GetFolderAsync(_client.PersonalNamespaces[0].Path);
        foreach (var name in path.Split('/'))
        {
            var existing = (await parent.GetSubfoldersAsync()).FirstOrDefault(folder => folder.Name == name);
            parent = existing ?? await parent.CreateAsync(name, isMessageFolder: true) ?? throw new InvalidOperationException("No folder.");
        }

        return parent;
    }

    public async Task DeleteFolderAsync(string path)
    {
        try
        {
            await (await _client.GetFolderAsync(path)).DeleteAsync();
        }
        catch (FolderNotFoundException)
        {
            // Nothing to clean up.
        }
    }

    /// <summary>All copies of a message in all folders, as soon as there are as many as expected.</summary>
    public async Task<IReadOnlyList<Delivered>> WaitAsync(string subject, int count = 1, int seconds = 40)
    {
        var time = Stopwatch.StartNew();
        while (true)
        {
            var found = await FindAsync(subject);
            if (found.Count >= count || time.Elapsed.TotalSeconds > seconds)
            {
                return found;
            }

            await Task.Delay(300);
        }
    }

    public async Task<IReadOnlyList<Delivered>> FindAsync(string subject)
    {
        var result = new List<Delivered>();
        foreach (var folder in await FoldersAsync())
        {
            await folder.OpenAsync(FolderAccess.ReadOnly);
            foreach (var id in await folder.SearchAsync(SearchQuery.SubjectContains(subject)))
            {
                var flags = (await folder.FetchAsync([id], MessageSummaryItems.Flags))[0].Flags ?? MessageFlags.None;
                result.Add(new Delivered(folder.FullName, flags & (MessageFlags.Seen | MessageFlags.Flagged), await folder.GetMessageAsync(id)));
            }

            await folder.CloseAsync();
        }

        return result;
    }

    public async Task PurgeAsync(string subject)
    {
        foreach (var folder in await FoldersAsync())
        {
            await folder.OpenAsync(FolderAccess.ReadWrite);
            var ids = await folder.SearchAsync(SearchQuery.SubjectContains(subject));
            if (ids.Count > 0)
            {
                await folder.AddFlagsAsync(ids, MessageFlags.Deleted, silent: true);
                await folder.ExpungeAsync(ids);
            }

            await folder.CloseAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DisconnectAsync(quit: true);
        _client.Dispose();
    }

    private async Task<IEnumerable<IMailFolder>> FoldersAsync() => (await _client.GetFoldersAsync(_client.PersonalNamespaces[0]))
        .Where(folder => folder.Exists && (folder.Attributes & (FolderAttributes.NoSelect | FolderAttributes.NonExistent)) == 0);
}
