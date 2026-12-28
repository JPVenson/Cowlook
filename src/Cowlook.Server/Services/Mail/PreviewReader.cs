using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Mail;

/// <summary>Fetches the previews of messages that were stored without one, when somebody looks at them (D-116).</summary>
internal static class PreviewReader
{
    public static async Task ReadAsync(IMailboxEngine engine, AccountScope account, FolderDto folder, FolderCursor cursor, IReadOnlyList<MessageId> ids)
    {
        try
        {
            await engine.RunAsync(account, JobPriority.Fill, async (store, services) =>
            {
                var messages = services.GetRequiredService<IMessageRepository>();
                var uids = await messages.ListWithoutPreviewAsync(account, folder.Id, ids, CancellationToken.None);
                if (uids.Count == 0)
                {
                    return true;
                }

                var previews = await store.ReadPreviewsAsync(new(folder.Path, cursor.UidValidity, uids), CancellationToken.None);
                await using (var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(CancellationToken.None))
                {
                    var change = await services.GetRequiredService<IChangeScopeRepository>().AdvanceAsync(account, StateTypes.Message, CancellationToken.None);

                    // Whoever has none gets an empty one, so that nobody asks again.
                    await messages.SetPreviewsAsync(account, folder.Id, uids.ToDictionary(uid => uid, uid => previews.GetValueOrDefault(uid) ?? ""), change, CancellationToken.None);
                    await transaction.CommitAsync(CancellationToken.None);
                }

                await services.GetRequiredService<ChangePublisher>().PublishAsync(account, [StateTypes.Message], [folder.Id], null, CancellationToken.None);
                return true;
            }, CancellationToken.None);
        }
        catch (Exception exception) when (exception is BackEndUnavailableException or BackEndRefusedException or CredentialRefusedException
            or FolderChangedException or ResourceNotFoundException)
        {
            // The list is complete without previews. The next look at it asks again.
        }
    }
}
