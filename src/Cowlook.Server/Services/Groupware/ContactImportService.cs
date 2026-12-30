using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;
using NodaTime;
using Model = Cowlook.Core.Contacts;

namespace Cowlook.Server.Services.Groupware;

internal sealed class ContactImportService(
    IContactRepository contacts, IGroupwareEngine engine, Model.IContactFileReader reader, Model.IContactCardEditor editor, ContactIndexer indexer, IMessageContentService messages, TimeProvider clock) : IContactImportService
{
    private const int MostShown = 50;

    public async Task<AttachedContacts> PreviewAsync(PrincipalScope scope, Guid messageId, string partId, CancellationToken cancellationToken)
    {
        await using var file = (await messages.OpenPartAsync(scope, messageId, partId, cancellationToken)).Content;
        var items = await ReadAsync(file, Model.ContactCardVersion.V4, cancellationToken);
        return new([.. items.Where(item => item.List is null).Take(MostShown).Select(item => indexer.Parse(item.Raw)).OfType<Model.Contact>().Select(contact => ContactDescription.Create(
            new(Guid.Empty, Guid.Empty, Guid.Empty, contact.Kind.ToName(), contact.DisplayName, contact.DisplayName, contact.Emails is [var email, ..] ? email.Address : null, contact.Phones is [var phone, ..] ? phone.Number : null,
                contact.Organization?.Name, contact.JobTitle, null, HasPhoto: false, CanEdit: false, ""), contact, []))], items.Count);
    }

    public async Task<ImportResponse> ImportAsync(PrincipalScope scope, Guid bookId, Stream file, int start, CancellationToken cancellationToken)
    {
        var book = (await contacts.ListBooksAsync(scope, cancellationToken)).FirstOrDefault(book => book.Id.Value == bookId) ?? throw new ResourceNotFoundException("address book");
        if (!book.Listed.IsWritable)
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "The address book is read-only.");
        }

        var items = await ReadAsync(file, book.Listed.CardVersion, cancellationToken);
        var (created, existing, failed, position, started) = (0, 0, 0, Math.Clamp(start, 0, items.Count), clock.GetTimestamp());
        while (position < items.Count && (position == start || clock.GetElapsedTime(started) < ImportFile.LongestRun))
        {
            // A list finds its members in the cache, so nobody of them may still be on the way.
            var isList = items[position].List is not null;
            var chunk = items.Skip(position).TakeWhile(item => item.List is not null == isList).Take(ImportFile.ChunkSize).ToList();
            var done = await engine.RunAsync(new(scope.PrincipalId, book.AccountId), (providers, services) => StoreAsync(providers.Contacts, services, new(scope.PrincipalId, book.AccountId), book, chunk), cancellationToken);
            (created, existing, failed, position) = (created + done.Created, existing + done.Existing, failed + done.Failed, position + chunk.Count);
        }

        return new(items.Count, created, existing, failed, position < items.Count ? position : null);
    }

    private async Task<IReadOnlyList<Model.ContactFileItem>> ReadAsync(Stream file, Model.ContactCardVersion version, CancellationToken cancellationToken)
    {
        using var content = await ImportFile.ReadAsync(file, cancellationToken);
        try
        {
            return reader.Read(content.GetBuffer().AsSpan(0, (int)content.Length), version);
        }
        catch (ProviderException exception) when (exception.Kind is ProviderErrorKind.Rejected or ProviderErrorKind.LimitExceeded)
        {
            throw new GroupwareRefusedException(exception.Kind == ProviderErrorKind.Rejected ? ProblemCodes.NoContacts : ProblemCodes.LimitExceeded, exception.Diagnostic);
        }
    }

    private async Task<(int Created, int Existing, int Failed)> StoreAsync(
        Model.IContactsProvider provider, IServiceProvider services, AccountScope account, AddressBookDto book, IReadOnlyList<Model.ContactFileItem> chunk)
    {
        var writer = services.GetRequiredService<ContactWriter>();
        var repository = services.GetRequiredService<IContactRepository>();
        var known = (await repository.FindUidsAsync(account, book.Id, [.. chunk.Select(item => UidKey.From(item.Uid))], CancellationToken.None)).ToHashSet(StringComparer.Ordinal);
        var (stored, created, existing, failed) = (new List<IndexedContactDto>(), 0, 0, 0);
        try
        {
            foreach (var item in chunk)
            {
                if (known.Contains(UidKey.From(item.Uid)))
                {
                    existing++;
                    continue;
                }

                var result = await TryCreateAsync(provider, writer, repository, account, book, item);
                if (result?.Current is { } current)
                {
                    stored.Add(indexer.Index(current, null));
                }

                (created, existing, failed) = result?.Outcome switch
                {
                    WriteOutcome.Applied or WriteOutcome.Unconfirmed => (created + 1, existing, failed),
                    WriteOutcome.AlreadyExists => (created, existing + 1, failed),
                    _ => (created, existing, failed + 1)
                };
            }
        }
        finally
        {
            // What the server has is shown, even if it stops answering in the middle.
            if (stored.Count != 0)
            {
                await writer.StoreAsync(account, book.Id, stored);
            }
        }

        return (created, existing, failed);
    }

    /// <returns>Null if the server does not take this one. It may take the next.</returns>
    private async Task<WriteResult?> TryCreateAsync(Model.IContactsProvider provider, ContactWriter writer, IContactRepository repository, AccountScope account, AddressBookDto book, Model.ContactFileItem item)
    {
        try
        {
            var raw = item.Raw;
            if (item.List is { } list)
            {
                // The file names its people by their UID. Whoever is not in the address book has at least an address, or cannot be found.
                var behind = await repository.FindMembersAsync(account, [.. list.Members.Select(ContactWriter.ReferenceOf).OfType<string>()], CancellationToken.None);
                var wanted = list.Members.Select(member => member.Address is { } address ? new ContactMemberDraft(member.Name, address)
                    : ContactWriter.ReferenceOf(member) is { } reference && behind.GetValueOrDefault(reference) is { Summary.Emails: [var first, ..] } known ? new ContactMemberDraft(known.Summary.DisplayName, first) : null).OfType<ContactMemberDraft>().ToList();
                raw = editor.CreateList(list with { Members = await writer.FindMembersAsync(provider, account, book, wanted, []) }, provider.ListFormat, book.Listed.CardVersion, Instant.FromDateTimeOffset(clock.GetUtcNow()));
            }

            return await provider.CreateAsync(new(book.Listed.RemoteKey, item.Name, PayloadFormat.VCard, raw), CancellationToken.None);
        }
        catch (Exception exception) when (exception is FormatException or GroupwareRefusedException
            or ProviderException { Kind: ProviderErrorKind.Rejected or ProviderErrorKind.AlreadyExists or ProviderErrorKind.NotSupported or ProviderErrorKind.LimitExceeded })
        {
            return null;
        }
    }
}
