using System.Security.Cryptography;
using System.Text;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Microsoft.AspNetCore.DataProtection;

namespace Cowlook.Server.Services.Compose;

/// <summary>
/// Keeps subject and text of a message that will be encrypted unreadable in the store. They can hold what somebody else has sent in
/// confidence, and a copy of the database should not give that away.
/// </summary>
internal sealed class SecretDraftRepository(IDraftRepository inner, IDataProtectionProvider protection) : IDraftRepository
{
    private const string Mark = "cowlook-protected:";
    private readonly IDataProtector _protector = protection.CreateProtector("Cowlook.Draft.v1");

    public async Task<IReadOnlyList<DraftDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) => [.. (await inner.ListAsync(scope, cancellationToken)).Select(Open)];

    public async Task<DraftDto?> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) => await inner.FindAsync(scope, id, cancellationToken) is { } draft ? Open(draft) : null;

    public void Add(AccountScope scope, DraftDto draft, long change) => inner.Add(scope, Close(draft), change);

    public Task<bool> UpdateAsync(AccountScope scope, DraftDto draft, int expectedRevision, Guid? expectedLock, long change, CancellationToken cancellationToken) =>
        inner.UpdateAsync(scope, Close(draft), expectedRevision, expectedLock, change, cancellationToken);

    public Task<(bool IsKnown, DraftCopyDto? Before)> SetCopyAsync(AccountScope scope, Guid id, DraftCopyDto? copy, long change, CancellationToken cancellationToken) =>
        inner.SetCopyAsync(scope, id, copy, change, cancellationToken);

    public Task DeleteAsync(AccountScope scope, Guid id, CancellationToken cancellationToken) => inner.DeleteAsync(scope, id, cancellationToken);

    public void AddAttachment(AccountScope scope, Guid draftId, DraftAttachmentDto attachment) => inner.AddAttachment(scope, draftId, attachment);

    public Task DeleteAttachmentAsync(AccountScope scope, Guid draftId, Guid attachmentId, CancellationToken cancellationToken) =>
        inner.DeleteAttachmentAsync(scope, draftId, attachmentId, cancellationToken);

    public Task DeleteByCopyAsync(AccountScope scope, string path, IReadOnlyCollection<long> uids, CancellationToken cancellationToken) =>
        inner.DeleteByCopyAsync(scope, path, uids, cancellationToken);

    public Task<IReadOnlyList<(AccountScope Account, Guid Id)>> ListWithoutCopyAsync(DateTimeOffset before, CancellationToken cancellationToken) => inner.ListWithoutCopyAsync(before, cancellationToken);

    public Task<IReadOnlyList<(AccountScope Account, Guid Id)>> ListUntouchedAsync(DateTimeOffset before, CancellationToken cancellationToken) => inner.ListUntouchedAsync(before, cancellationToken);

    private DraftDto Close(DraftDto draft) => draft.Encrypts ? draft with { Subject = Close(draft.Subject), Html = Close(draft.Html) } : draft;

    private string Close(string text) => Mark + Convert.ToBase64String(_protector.Protect(Encoding.UTF8.GetBytes(text)));

    private DraftDto Open(DraftDto draft) => draft.Encrypts ? draft with { Subject = Open(draft.Subject), Html = Open(draft.Html) } : draft;

    private string Open(string text)
    {
        if (!text.StartsWith(Mark, StringComparison.Ordinal))
        {
            return text;
        }

        try
        {
            return Encoding.UTF8.GetString(_protector.Unprotect(Convert.FromBase64String(text[Mark.Length..])));
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            // The key ring of the server is another one than when this was written.
            return "";
        }
    }
}
