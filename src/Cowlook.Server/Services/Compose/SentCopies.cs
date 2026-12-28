using System.Text;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Compose;

/// <summary>Puts a message that has left into the folder where the person looks for it.</summary>
internal sealed class SentCopies(ComposeFiles files)
{
    /// <summary>The same once more does nothing, because the copy is found by its Message-ID.</summary>
    public async Task StoreAsync(IMailStore store, IServiceProvider services, AccountScope account, SendOperationDto item)
    {
        // The folder of the sender if it is still there, otherwise the usual one.
        var scope = new PrincipalScope(account.PrincipalId);
        var folders = await services.GetRequiredService<IFolderRepository>().ListAsync(scope, [account.AccountId], CancellationToken.None);
        var wanted = AddressPattern.Choose((await services.GetRequiredService<IIdentityRepository>().ListAsync(scope, CancellationToken.None)).Where(identity => identity.AccountId == account.AccountId),
            identity => (identity.Address, identity.Origin), item.FromAddress)?.SentFolder;
        var sent = folders.FirstOrDefault(folder => folder.Id.Value == wanted && folder.IsSelectable)?.Path
            ?? folders.FirstOrDefault(folder => folder.Role == FolderRoles.Sent)?.Path ?? await store.CreateFolderAsync(null, "Sent", CancellationToken.None);
        if (await store.FindAsync(sent, item.InternetMessageId, CancellationToken.None) is not null)
        {
            return;
        }

        await using var copy = await OpenAsync(item);
        await store.AppendAsync(sent, copy, isDraft: false, item.DataStartedAt ?? item.CreatedAt, CancellationToken.None);
    }

    /// <summary>The message as the person has written it. Here, and only here, the hidden recipients are named.</summary>
    public async Task<Stream> OpenAsync(SendOperationDto item)
    {
        var copy = files.CreateTemporary();
        try
        {
            await copy.WriteAsync(Encoding.UTF8.GetBytes(item.BccHeader ?? ""));
            await using (var message = ComposeFiles.Open(files.PathOfMessage(item.Id)))
            {
                await message.CopyToAsync(copy);
            }

            copy.Position = 0;
            return copy;
        }
        catch
        {
            await copy.DisposeAsync();
            throw;
        }
    }
}
