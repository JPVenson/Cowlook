using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Providers;
using Cowlook.Core.Rendering;
using Cowlook.Core.Repositories;
using NodaTime;
using Model = Cowlook.Core.Contacts;

namespace Cowlook.Server.Services.Groupware;

internal sealed class ContactService(
    IContactRepository contacts, IAccountRepository accounts, IGroupwareEngine engine, GroupwareStore store, IServiceScopeFactory scopes, ObjectIndexer objects, ContactIndexer indexer,
    Model.IContactCardEditor editor, Model.IContactFileReader reader, TimeProvider clock) : IContactService
{
    private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ#";

    /// <summary>The whole list goes to the browser. Whoever knows more people sees initials for the rest.</summary>
    private const int MaxPhotos = 2_000;
    private const int MaxCompared = 20_000;
    private const int MaxDuplicates = 100;
    private const int MaxMerged = 20;

    public async Task<IReadOnlyList<AddressBookSummary>> ListBooksAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var books = await contacts.ListBooksAsync(scope, cancellationToken);
        var usual = FindDefault(books)?.Id;
        return [.. books.Select(book => new AddressBookSummary(book.Id.Value, book.AccountId.Value, book.Listed.Name, book.Listed.Kind.ToName(), book.Listed.IsWritable,
            book.Id == usual, book.ContactCount, book.ComparedAt is not null, book.Listed.Capabilities.HasFlag(Model.AddressBookCapabilities.Rename),
            CanDelete(book), book.Listed.Capabilities.HasFlag(Model.AddressBookCapabilities.Share), book.Listed.Capabilities.HasFlag(Model.AddressBookCapabilities.Leave), book.Listed.OwnerAddress))];
    }

    public async Task<AddressBookSummary> CreateBookAsync(PrincipalScope scope, AddressBookCreateRequest request, CancellationToken cancellationToken)
    {
        var account = (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == request.AccountId)?.Scope ?? throw new ResourceNotFoundException("account");
        if ((await contacts.ListBooksAsync(scope, cancellationToken)).All(book => book.Id.Value != request.Id))
        {
            await engine.RunAsync(account, async (providers, _) =>
            {
                var made = await providers.Contacts.CreateAddressBookAsync(request.Id, request.Name.Trim(), CancellationToken.None);
                await new GroupwareReader(account, scopes, objects, indexer, clock).ListBooksAsync(providers.Contacts, CancellationToken.None, (made.Key, new(request.Id)));
                return true;
            }, cancellationToken);
        }

        return (await ListBooksAsync(scope, cancellationToken)).FirstOrDefault(book => book.Id == request.Id) ?? throw new GroupwareRefusedException(ProblemCodes.AlreadyExists);
    }

    public async Task<AddressBookSummary> ChangeBookAsync(PrincipalScope scope, Guid id, AddressBookChangeRequest request, CancellationToken cancellationToken)
    {
        var book = await FindBookAsync(scope, id, cancellationToken);
        if (request.Name is not null && !book.Listed.Capabilities.HasFlag(Model.AddressBookCapabilities.Rename))
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "This address book cannot be renamed.");
        }

        if (request.IsDefault == true && !CanBeDefault(book))
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "New contacts cannot go to this address book.");
        }

        if (request.Name?.Trim() is { } name)
        {
            await ChangeBooksAsync(scope, book, provider => provider.RenameAddressBookAsync(book.Listed.RemoteKey, name, CancellationToken.None), cancellationToken);
        }

        if (request.IsDefault == true && !book.Listed.IsDefault)
        {
            // The other accounts first, so that there are never two.
            foreach (var other in (await contacts.ListBooksAsync(scope, cancellationToken)).Where(other => other.Listed.IsDefault && other.AccountId != book.AccountId).ToArray())
            {
                var its = new AccountScope(scope.PrincipalId, other.AccountId);
                await store.ChangeAsync(its, StateTypes.AddressBook, null, _ => contacts.SetDefaultBookAsync(its, null, cancellationToken), cancellationToken);
            }

            var account = new AccountScope(scope.PrincipalId, book.AccountId);
            await store.ChangeAsync(account, StateTypes.AddressBook, null, _ => contacts.SetDefaultBookAsync(account, book.Id, cancellationToken), cancellationToken);
        }

        return (await ListBooksAsync(scope, cancellationToken)).FirstOrDefault(other => other.Id == id) ?? throw new ResourceNotFoundException("address book");
    }

    public async Task DeleteBookAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var book = await FindBookAsync(scope, id, cancellationToken);
        var isLeaving = book.Listed.Capabilities.HasFlag(Model.AddressBookCapabilities.Leave);
        if (!isLeaving && !CanDelete(book))
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "This address book cannot be deleted.");
        }

        await ChangeBooksAsync(scope, book, provider => isLeaving && provider.Sharing is { } sharing
            ? sharing.UnsubscribeAsync(book.Listed.RemoteKey, CancellationToken.None) : provider.DeleteAddressBookAsync(book.Listed.RemoteKey, CancellationToken.None), cancellationToken);
    }

    public async Task<ContactWindow> QueryAsync(PrincipalScope scope, ContactQuery query, CancellationToken cancellationToken)
    {
        var books = (await contacts.ListBooksAsync(scope, cancellationToken)).ToDictionary(book => book.Id);
        if (query.AddressBookIds?.Any(id => !books.ContainsKey(new(id))) == true)
        {
            throw new ResourceNotFoundException("address book");
        }

        IReadOnlyCollection<AddressBookId> chosen = query.AddressBookIds is { } wanted ? [.. wanted.Select(id => new AddressBookId(id))] : books.Keys;
        var words = SearchText.ToWords(query.Text) ?? [];
        Model.ContactKind? kind = query.Kind is { } name ? GroupwareInput.ToValue<Model.ContactKind>(name) : null;
        string[]? addresses = query.Addresses is null ? null : [.. query.Addresses.Select(address => SearchText.Fold(address))];
        var counts = await contacts.CountByInitialAsync(scope, chosen, words, kind, cancellationToken, addresses);
        var rows = await contacts.ListAsync(scope, chosen, words, kind, query.Position, query.Limit, cancellationToken, addresses);
        var letters = new Dictionary<string, int>();
        var position = 0;
        foreach (var letter in Letters.Where(counts.ContainsKey))
        {
            letters.Add(letter.ToString(), position);
            position += counts[letter];
        }

        return new([.. rows.Select(row => ToSummary(row, books[row.AddressBookId]))], position, query.Position, letters);
    }

    public async Task<ContactDetail> GetAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        await DescribeAsync(contacts, scope, await FindAsync(contacts, scope, new(id), cancellationToken), cancellationToken);

    public async Task<ContactDetail> CreateAsync(PrincipalScope scope, ContactCreateRequest request, CancellationToken cancellationToken)
    {
        var books = await contacts.ListBooksAsync(scope, cancellationToken);
        var book = (request.AddressBookId is { } wanted ? books.FirstOrDefault(book => book.Id.Value == wanted) : FindDefault(books)) ?? throw new ResourceNotFoundException("address book");
        if (await contacts.FindAsync(scope, new(request.Id), cancellationToken) is { } existing)
        {
            // Sent once more after a lost answer.
            return await DescribeAsync(contacts, scope, existing, cancellationToken);
        }

        CheckWritable(book);
        var account = new AccountScope(scope.PrincipalId, book.AccountId);
        var draft = request.Contact;
        if (draft.Members is { } wantedMembers)
        {
            CheckMembers(wantedMembers, "/contact/members");
            var title = Clean(draft.DisplayName) ?? throw GroupwareRefusedException.Invalid("/contact/displayName", "A list needs a name.");
            if (draft with { DisplayName = null, Notes = null, Members = null } != new ContactDraft())
            {
                throw GroupwareRefusedException.Invalid("/contact", "A list has only a name, notes and members.");
            }

            await engine.RunAsync(account, async (providers, services) =>
            {
                var writer = services.GetRequiredService<ContactWriter>();
                var members = await writer.FindMembersAsync(providers.Contacts, account, book, wantedMembers, []);
                await writer.CreateAsync(providers.Contacts, account, book, request.Id,
                    editor.CreateList(new(request.Id.ToString("D"), title, Clean(draft.Notes), members), providers.Contacts.ListFormat, book.Listed.CardVersion, Now()));
                return true;
            }, cancellationToken);
            return await GetAsync(scope, request.Id, cancellationToken);
        }

        var name = ToName(draft.Name);
        var displayName = Clean(draft.DisplayName) ?? MakeDisplayName(name, Clean(draft.Company), Clean(draft.Emails is [var first, ..] ? first.Address : null))
            ?? throw GroupwareRefusedException.Invalid("/contact/name", "A name, a company or an address is needed.");
        var raw = editor.Create(new()
        {
            Uid = request.Id.ToString("D"),
            DisplayName = displayName,
            Name = name,
            Emails = ToEmails(draft.Emails ?? [], "/contact/emails"),
            Phones = ToPhones(draft.Phones ?? []),
            Addresses = ToAddresses(draft.Addresses ?? [], "/contact/addresses"),
            WebAddresses = ToWebAddresses(draft.WebAddresses ?? [], [], "/contact/webAddresses"),
            Birthday = ToBirthday(draft.Birthday, "/contact/birthday"),
            Organization = ToOrganization(draft.Company, draft.Department),
            JobTitle = Clean(draft.JobTitle),
            Note = Clean(draft.Notes),
            Photo = CheckPhoto(draft.Photo, "/contact/photo")
        }, book.Listed.CardVersion, Now());
        await engine.RunAsync(account, async (providers, services) =>
        {
            await services.GetRequiredService<ContactWriter>().CreateAsync(providers.Contacts, account, book, request.Id, raw);
            return true;
        }, cancellationToken);
        return await GetAsync(scope, request.Id, cancellationToken);
    }

    public async Task<ContactDetail> ChangeAsync(PrincipalScope scope, Guid id, ContactChangeRequest request, string? ifMatch, CancellationToken cancellationToken)
    {
        var photo = CheckPhoto(request.Photo, "/photo");
        var members = request.Members is { } wantedMembers ? await FindMembersAsync(scope, new(id), wantedMembers, cancellationToken) : null;
        await WriteAsync(scope, new(id), ifMatch, raw =>
        {
            var old = indexer.Parse(raw) ?? throw new GroupwareRefusedException(ProblemCodes.ProviderRefused, "The stored contact is damaged.");
            if (old.Kind == Model.ContactKind.List)
            {
                return request with { DisplayName = null, Notes = null, Members = null } == new ContactChangeRequest()
                    ? editor.Update(raw, new() { DisplayName = Clean(request.DisplayName), Note = GroupwareInput.ToChange(request.Notes), Members = members }, Now())
                    : throw GroupwareRefusedException.Invalid("", "A list has only a name, notes and members.");
            }

            var name = request.Name is null ? null : ToName(request.Name);
            var organization = request.Company is null && request.Department is null ? old.Organization : ToOrganization(
                request.Company ?? old.Organization?.Name, request.Department ?? (old.Organization?.Units is [var unit, ..] ? unit : null));

            var emails = request.Emails is { } wanted ? ToEmails(wanted, "/emails") : null;

            // A display name that was made from the other fields goes on following them. One that somebody chose stays.
            var follows = old.DisplayName == MakeDisplayName(old.Name, old.Organization?.Name, FirstOf(old.Emails));
            var made = MakeDisplayName(request.Name is null ? old.Name : name, organization?.Name, FirstOf(emails ?? old.Emails));
            return editor.Update(raw, new()
            {
                DisplayName = Clean(request.DisplayName) ?? (follows ? made : null),
                Name = GroupwareInput.ChangeIf(request.Name is not null, name),
                Emails = emails,
                Phones = request.Phones is { } phones ? ToPhones(phones) : null,
                Addresses = request.Addresses is { } addresses ? ToAddresses(addresses, "/addresses") : null,
                WebAddresses = request.WebAddresses is { } pages ? ToWebAddresses(pages, old.WebAddresses, "/webAddresses") : null,
                Birthday = GroupwareInput.ChangeIf(request.Birthday is not null || request.RemoveBirthday, request.RemoveBirthday ? null : ToBirthday(request.Birthday, "/birthday")),
                Organization = GroupwareInput.ChangeIf(request.Company is not null || request.Department is not null, organization),
                JobTitle = GroupwareInput.ToChange(request.JobTitle),
                Note = GroupwareInput.ToChange(request.Notes),
                Photo = photo,
                RemovePhoto = request.RemovePhoto
            }, Now());
        }, cancellationToken);
        return await GetAsync(scope, id, cancellationToken);
    }

    public async Task MoveAsync(PrincipalScope scope, Guid id, ContactMoveRequest request, CancellationToken cancellationToken)
    {
        var target = await FindBookAsync(scope, request.AddressBookId, cancellationToken);
        if (await contacts.FindAsync(scope, new(id), cancellationToken) is not { } known)
        {
            // Sent once more after a lost answer.
            _ = await contacts.FindAsync(scope, new(request.NewId), cancellationToken) is { } arrived && arrived.AddressBookId == target.Id ? arrived : throw new ResourceNotFoundException("contact");
            return;
        }

        if (known.AddressBookId == target.Id)
        {
            return;
        }

        var source = await FindBookAsync(scope, known.AddressBookId.Value, cancellationToken);
        CheckWritable(source);
        CheckWritable(target);
        if (known.Summary.Kind == Model.ContactKind.List)
        {
            throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "A list stays with the people it names.");
        }

        // The copy comes first, so that nobody is lost if the way is interrupted.
        var raw = target.Listed.CardVersion == source.Listed.CardVersion ? known.Raw! : reader.Read(Encoding.UTF8.GetBytes(known.Raw!), target.Listed.CardVersion)[0].Raw;
        var account = new AccountScope(scope.PrincipalId, target.AccountId);
        await engine.RunAsync(account, async (providers, services) =>
        {
            await services.GetRequiredService<ContactWriter>().TakeOverAsync(providers.Contacts, account, target, request.NewId, raw);
            return true;
        }, cancellationToken);
        try
        {
            await DeleteAsync(scope, id, GroupwareMapping.ToEtag(known.Change), CancellationToken.None);
        }
        catch (GroupwareRefusedException exception) when (exception.Code == ProblemCodes.StateMismatch)
        {
            // Somebody has changed the original in between, so the copy is out of date and goes again.
            await DeleteAsync(scope, request.NewId, null, CancellationToken.None);
            throw;
        }
        catch (ResourceNotFoundException)
        {
            // It was deleted in between. Here it is where the person wants it.
        }
    }

    public async Task<ContactDuplicateList> ListDuplicatesAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var books = (await contacts.ListBooksAsync(scope, cancellationToken)).Where(book => book.Listed.IsWritable).ToDictionary(book => book.Id);
        var people = await contacts.ListAsync(scope, books.Keys, [], null, 0, MaxCompared, cancellationToken);
        return new([.. ContactMatches.Find([.. people.Where(contact => contact.Summary.Kind != Model.ContactKind.List)]).Take(MaxDuplicates)
            .Select(group => new ContactDuplicates([.. group.Take(MaxMerged).Select(contact => ToSummary(contact, books[contact.AddressBookId]))]))]);
    }

    public async Task<ContactDetail> MergeAsync(PrincipalScope scope, Guid id, ContactMergeRequest request, CancellationToken cancellationToken)
    {
        var books = (await contacts.ListBooksAsync(scope, cancellationToken)).ToDictionary(book => book.Id);
        var target = await FindAsync(contacts, scope, new(id), cancellationToken);
        var others = new List<(ContactDto Stored, Model.Contact Content)>();
        foreach (var other in request.ContactIds.Distinct().Where(other => other != id))
        {
            // One that is gone was merged by a request whose answer was lost.
            if (await contacts.FindAsync(scope, new(other), cancellationToken) is { } stored)
            {
                CheckWritable(books[stored.AddressBookId]);
                others.Add((stored, indexer.Parse(stored.Raw!) ?? throw new GroupwareRefusedException(ProblemCodes.ProviderRefused, "The stored contact is damaged.")));
            }
        }

        if (others.Append((target, indexer.Parse(target.Raw!)!)).Any(entry => entry.Item2?.Kind != Model.ContactKind.Person && entry.Item2?.Kind != Model.ContactKind.Organization))
        {
            throw GroupwareRefusedException.Invalid("/contactIds", "A list cannot become one with somebody.");
        }

        if (others.Count == 0)
        {
            return await GetAsync(scope, id, cancellationToken);
        }

        // First everything is in one place, and only then the others go.
        await WriteAsync(scope, new(id), null, raw =>
        {
            var contact = indexer.Parse(raw) ?? throw new GroupwareRefusedException(ProblemCodes.ProviderRefused, "The stored contact is damaged.");
            var photo = contact.Photo is null ? others.Select(other => indexer.ReadPhoto(other.Stored.Raw!)).FirstOrDefault(picture => picture is not null) : null;
            return editor.Update(raw, ContactMatches.Combine(contact, [.. others.Select(other => other.Content)], photo), Now());
        }, cancellationToken);
        foreach (var other in others)
        {
            await RenameInListsAsync(scope, other.Stored, async () =>
            {
                try
                {
                    await DeleteAsync(scope, other.Stored.Id.Value, null, CancellationToken.None);
                }
                catch (ResourceNotFoundException)
                {
                    // Somebody else has deleted it in between.
                }
            }, cancellationToken);
        }

        return await GetAsync(scope, id, cancellationToken);
    }

    /// <summary>Distribution lists name their members by the card. Those that name one that goes get another one with the same address.</summary>
    private async Task RenameInListsAsync(PrincipalScope scope, ContactDto gone, Func<Task> delete, CancellationToken cancellationToken)
    {
        var account = new AccountScope(scope.PrincipalId, gone.AccountId);
        var book = await FindBookAsync(scope, gone.AddressBookId.Value, cancellationToken);
        var reference = UidKey.From(Uri.UnescapeDataString(gone.RemoteKey[(gone.RemoteKey.LastIndexOf('/') + 1)..]));
        var uid = indexer.Parse(gone.Raw!)?.Uid is { } name ? UidKey.From(name) : null;
        var affected = new List<(ContactId List, IReadOnlyList<Model.ContactMember> Staying, IReadOnlyList<ContactMemberDraft> Wanted)>();
        foreach (var list in await contacts.ListAsync(scope, [book.Id], [], Model.ContactKind.List, 0, MaxCompared, cancellationToken))
        {
            var members = indexer.Parse((await FindAsync(contacts, scope, list.Id, cancellationToken)).Raw!)?.Members ?? [];
            var leaving = members.Where(member => ContactWriter.ReferenceOf(member) is { } its && (its == reference || its == uid)).ToArray();
            if (leaving.Length > 0)
            {
                var known = await contacts.FindMembersAsync(account, [.. members.Select(ContactWriter.ReferenceOf).OfType<string>()], cancellationToken);
                affected.Add((list.Id, [.. members.Except(leaving)], [.. members.Select(member => (member.Name, Address: member.Address ?? AddressOf(member, known))).Where(member => member.Address is not null)
                    .Select(member => new ContactMemberDraft(member.Name, member.Address!))]));
            }
        }

        await delete();
        foreach (var (list, staying, wanted) in affected)
        {
            var members = await engine.RunAsync(account, (providers, services) => services.GetRequiredService<ContactWriter>().FindMembersAsync(providers.Contacts, account, book, wanted, staying), CancellationToken.None);
            await WriteAsync(scope, list, null, raw => editor.Update(raw, new() { Members = members }, Now()), CancellationToken.None);
        }

        static string? AddressOf(Model.ContactMember member, IReadOnlyDictionary<string, ContactDto> known) =>
            ContactWriter.ReferenceOf(member) is { } its && known.GetValueOrDefault(its)?.Summary.Emails is [var first, ..] ? first : null;
    }

    public Task DeleteAsync(PrincipalScope scope, Guid id, string? ifMatch, CancellationToken cancellationToken) => WriteAsync(scope, new(id), ifMatch, _ => null, cancellationToken);

    public async Task<ContactPhotoList> ListPhotosAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        new([.. (await contacts.ListPhotosAsync(scope, MaxPhotos, cancellationToken)).SelectMany(row => row.Emails.Select(address => new ContactPhoto(address, row.Id.Value, GroupwareMapping.ToEtag(row.Change))))]);

    public async Task<byte[]> ReadPhotoAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        indexer.ReadPhoto((await FindAsync(contacts, scope, new(id), cancellationToken)).Raw!) ?? throw new ResourceNotFoundException("photo");

    /// <summary>Only what phones and SOGo show as well. The bytes tell what it is, not a name.</summary>
    private static byte[]? CheckPhoto(byte[]? photo, string pointer) => photo is null || RasterImage.Detect(photo) is "image/jpeg" or "image/png" ? photo
        : throw GroupwareRefusedException.Invalid(pointer, "This is no JPEG or PNG picture.");

    /// <summary>The server fills the collected one by itself.</summary>
    private static bool CanBeDefault(AddressBookDto book) => book.Listed is { IsWritable: true, Kind: Model.AddressBookKind.Personal or Model.AddressBookKind.Shared };

    /// <summary>New contacts need a place, so the usual address book stays.</summary>
    private static bool CanDelete(AddressBookDto book) => book.Listed.Capabilities.HasFlag(Model.AddressBookCapabilities.Delete) && !book.Listed.IsDefault;

    private async Task<AddressBookDto> FindBookAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await contacts.ListBooksAsync(scope, cancellationToken)).FirstOrDefault(book => book.Id.Value == id) ?? throw new ResourceNotFoundException("address book");

    private Task<bool> ChangeBooksAsync(PrincipalScope scope, AddressBookDto book, Func<Model.IContactsProvider, Task> change, CancellationToken cancellationToken)
    {
        var account = new AccountScope(scope.PrincipalId, book.AccountId);
        return engine.RunAsync(account, async (providers, _) =>
        {
            await change(providers.Contacts);
            await new GroupwareReader(account, scopes, objects, indexer, clock).ListBooksAsync(providers.Contacts, CancellationToken.None);
            return true;
        }, cancellationToken);
    }

    private static AddressBookDto? FindDefault(IReadOnlyList<AddressBookDto> books) =>
        books.FirstOrDefault(book => book.Listed.IsDefault) ?? books.FirstOrDefault(book => book.Listed.IsWritable);

    private static void CheckWritable(AddressBookDto book)
    {
        if (!book.Listed.IsWritable)
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "The address book is read-only.");
        }
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static Model.ContactName? ToName(ContactName? name) =>
        name is null ? null : new Model.ContactName(Clean(name.Family), Clean(name.Given), Clean(name.Additional), Clean(name.Prefix), Clean(name.Suffix)) is { IsEmpty: false } result ? result : null;

    private static string? Compose(Model.ContactName? name) => name is null ? null
        : Clean(string.Join(' ', new[] { name.Prefix, name.Given, name.Additional, name.Family, name.Suffix }.Where(part => !string.IsNullOrEmpty(part))));

    private static string? MakeDisplayName(Model.ContactName? name, string? company, string? address) => Compose(name) ?? company ?? address;

    private static string? FirstOf(IReadOnlyList<Model.ContactEmail> emails) => emails is [var email, ..] ? email.Address : null;

    private static Model.ContactOrganization? ToOrganization(string? company, string? department) =>
        Clean(company) is null && Clean(department) is null ? null : new(Clean(company), Clean(department) is { } unit ? [unit] : []);

    private static IReadOnlyList<Model.ContactEmail> ToEmails(IReadOnlyList<ContactEmail> emails, string pointer) => [.. emails.Select((email, index) =>
        email.Address.Trim() is var address && IsAddress(address)
            ? new Model.ContactEmail(address, GroupwareInput.ToValue<Model.ContactValueUse>(email.Use), email.IsPreferred, Clean(email.Label))
            : throw GroupwareRefusedException.Invalid($"{pointer}/{index}/address", "This is no mail address."))];

    private static bool IsAddress(string text) => text.Contains('@', StringComparison.Ordinal) && !text.Any(sign => char.IsWhiteSpace(sign) || char.IsControl(sign));

    private static IReadOnlyList<Model.ContactPhone> ToPhones(IReadOnlyList<ContactPhone> phones) => [.. phones.Select(phone => new Model.ContactPhone(phone.Number.Trim(),
        GroupwareInput.ToValue<Model.PhoneKind>(phone.Kind), GroupwareInput.ToValue<Model.ContactValueUse>(phone.Use), phone.IsPreferred, Clean(phone.Label)))];

    private static IReadOnlyList<Model.ContactAddress> ToAddresses(IReadOnlyList<ContactAddress> addresses, string pointer) => [.. addresses.Select((address, index) =>
        new Model.ContactAddress(Clean(address.Street)?.ReplaceLineEndings("\n"), Clean(address.PostalCode), Clean(address.City), Clean(address.Region), Clean(address.Country), Clean(address.PostOfficeBox),
            Clean(address.Extension), GroupwareInput.ToValue<Model.ContactValueUse>(address.Use), address.IsPreferred, Clean(address.Label)) is { IsEmpty: false } result
            ? result : throw GroupwareRefusedException.Invalid($"{pointer}/{index}", "The address is empty."))];

    /// <summary>What another program has stored may stay, whatever it is.</summary>
    private static IReadOnlyList<Model.ContactWebAddress> ToWebAddresses(IReadOnlyList<ContactWebAddress> pages, IReadOnlyList<Model.ContactWebAddress> old, string pointer) =>
        [.. pages.Select((page, index) => new Model.ContactWebAddress(
            (old.Any(known => known.Address == page.Address) ? page.Address : ContactWebAddress.Normalize(page.Address)) ?? throw GroupwareRefusedException.Invalid($"{pointer}/{index}/address", "This is no web address."),
            GroupwareInput.ToValue<Model.ContactValueUse>(page.Use), page.IsPreferred, Clean(page.Label)))];

    private static Model.ContactBirthday? ToBirthday(ContactBirthday? birthday, string pointer) => birthday is null ? null
        : birthday.Day <= DateTime.DaysInMonth(birthday.Year ?? 2000, birthday.Month) ? new(birthday.Year, birthday.Month, birthday.Day)
        : throw GroupwareRefusedException.Invalid($"{pointer}/day", "The month has no such day.");

    private static ContactSummary ToSummary(ContactDto contact, AddressBookDto book)
    {
        var summary = contact.Summary;
        return new(contact.Id.Value, contact.AddressBookId.Value, contact.AccountId.Value, summary.Kind.ToName(), summary.DisplayName, summary.SortName,
            summary.Emails is [var email, ..] ? email : null, summary.Phone, summary.Company, summary.JobTitle, summary.Kind == Model.ContactKind.List ? summary.MemberCount : null,
            summary.HasPhoto, book.Listed.IsWritable, GroupwareMapping.ToEtag(contact.Change));
    }

    private static async Task<ContactDto> FindAsync(IContactRepository repository, PrincipalScope scope, ContactId id, CancellationToken cancellationToken) =>
        await repository.FindAsync(scope, id, cancellationToken) ?? throw new ResourceNotFoundException("contact");

    private Instant Now() => Instant.FromDateTimeOffset(clock.GetUtcNow());

    private async Task<IReadOnlyList<Model.ContactMember>> FindMembersAsync(PrincipalScope scope, ContactId id, IReadOnlyList<ContactMemberDraft> wanted, CancellationToken cancellationToken)
    {
        CheckMembers(wanted, "/members");
        var list = await FindAsync(contacts, scope, id, cancellationToken);
        if (indexer.Parse(list.Raw!) is not { Kind: Model.ContactKind.List } content)
        {
            throw GroupwareRefusedException.Invalid("/members", "Only a list has members.");
        }

        var book = await FindBookAsync(scope, list.AddressBookId.Value, cancellationToken);
        CheckWritable(book);
        var account = new AccountScope(scope.PrincipalId, list.AccountId);
        return await engine.RunAsync(account, (providers, services) => services.GetRequiredService<ContactWriter>().FindMembersAsync(providers.Contacts, account, book, wanted, content.Members), cancellationToken);
    }

    private static void CheckMembers(IReadOnlyList<ContactMemberDraft> members, string pointer)
    {
        if (members.Index().FirstOrDefault(entry => !IsAddress(entry.Item.Address.Trim())) is { Item: not null } wrong)
        {
            throw GroupwareRefusedException.Invalid($"{pointer}/{wrong.Index}/address", "This is no mail address.");
        }
    }

    /// <param name="edit">Makes the new text. Null deletes the contact.</param>
    private async Task WriteAsync(PrincipalScope scope, ContactId id, string? ifMatch, Func<string, string?> edit, CancellationToken cancellationToken)
    {
        var known = await FindAsync(contacts, scope, id, cancellationToken);
        var book = (await contacts.ListBooksAsync(scope, cancellationToken)).Single(book => book.Id == known.AddressBookId);
        CheckWritable(book);
        var account = new AccountScope(scope.PrincipalId, known.AccountId);
        await engine.RunAsync(account, async (providers, services) =>
        {
            var repository = services.GetRequiredService<IContactRepository>();
            var current = await FindAsync(repository, scope, id, CancellationToken.None);
            var isStale = ifMatch is not null && ifMatch != "*" && ifMatch != GroupwareMapping.ToEtag(current.Change);
            for (var attempt = 0; !isStale; attempt++)
            {
                string? text;
                try
                {
                    text = edit(current.Raw!);
                }
                catch (FormatException)
                {
                    throw new GroupwareRefusedException(ProblemCodes.ProviderRefused, "The stored contact is damaged.");
                }

                if (text == current.Raw)
                {
                    return true;
                }

                var result = text is null
                    ? await providers.Contacts.DeleteAsync(current.RemoteKey, current.RemoteVersion ?? "", CancellationToken.None)
                    : await providers.Contacts.UpdateAsync(new(current.RemoteKey, current.RemoteVersion, PayloadFormat.VCard, text), CancellationToken.None);
                if (result.Current is not { } stored)
                {
                    await services.GetRequiredService<GroupwareStore>().ChangeAsync(account, StateTypes.Contact, [book.Id.Value], _ => repository.RemoveAsync(account, id, CancellationToken.None), CancellationToken.None);
                    return text is null ? true : throw new ResourceNotFoundException("contact");
                }

                await services.GetRequiredService<ContactWriter>().StoreAsync(account, book.Id, [indexer.Index(stored, id)]);
                current = await FindAsync(repository, scope, id, CancellationToken.None);
                if (result.Outcome == WriteOutcome.Applied || (result.Outcome == WriteOutcome.Unconfirmed && text is not null && edit(stored.Raw) == stored.Raw))
                {
                    return true;
                }

                // Somebody else was faster. Without a version the change is made once more on what is there now.
                isStale = attempt != 0 || ifMatch is not null;
            }

            throw new GroupwareRefusedException(ProblemCodes.StateMismatch)
            {
                CurrentEtag = GroupwareMapping.ToEtag(current.Change), Current = new(Contact: await DescribeAsync(repository, scope, current, CancellationToken.None))
            };
        }, cancellationToken);
    }

    private async Task<ContactDetail> DescribeAsync(IContactRepository repository, PrincipalScope scope, ContactDto stored, CancellationToken cancellationToken)
    {
        var book = (await repository.ListBooksAsync(scope, cancellationToken)).Single(book => book.Id == stored.AddressBookId);
        var contact = indexer.Parse(stored.Raw!) ?? throw new ResourceNotFoundException("contact");
        var members = contact.Members.Count == 0 ? new Dictionary<string, ContactDto>() : await repository.FindMembersAsync(new(scope.PrincipalId, stored.AccountId),
            [.. contact.Members.Select(ContactWriter.ReferenceOf).OfType<string>()], cancellationToken);
        return new(ToSummary(stored, book),
            contact.Name is { IsEmpty: false } name ? new(name.Given, name.Family, name.Additional, name.Prefix, name.Suffix) : null, contact.Nickname,
            [.. contact.Emails.Select(email => new ContactEmail(email.Address, email.Use.ToName(), email.IsPreferred, email.Label))],
            [.. contact.Phones.Select(phone => new ContactPhone(phone.Number, phone.Kind.ToName(), phone.Use.ToName(), phone.IsPreferred, phone.Label))],
            contact.Organization?.Name, contact.Organization?.Units is [var unit, ..] ? unit : null, contact.JobTitle, contact.Note, contact.Categories,
            [.. contact.Members.Select(member =>
            {
                var known = ContactWriter.ReferenceOf(member) is { } reference ? members.GetValueOrDefault(reference) : null;
                return new ContactMember(member.Name ?? known?.Summary.DisplayName, member.Address ?? (known?.Summary.Emails is [var email, ..] ? email : null), known?.Id.Value);
            })],
            contact.LastModifiedAt?.ToDateTimeOffset(),
            [.. contact.Addresses.Select(address => new ContactAddress(address.Street, address.PostalCode, address.City, address.Region, address.Country, address.PostOfficeBox, address.Extension,
                address.Use.ToName(), address.IsPreferred, address.Label))],
            contact.Birthday is { } birthday ? new(birthday.Month, birthday.Day, birthday.Year) : null,
            [.. contact.WebAddresses.Select(page => new ContactWebAddress(page.Address, page.Use.ToName(), page.IsPreferred, page.Label))]);
    }
}
