using System.Runtime.CompilerServices;
using System.Text;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Exports;
using Cowlook.Server.Services.Mail;
using Microsoft.Extensions.Localization;
using NodaTime;
using Model = Cowlook.Core.Contacts;

namespace Cowlook.Server.Services.Groupware;

internal sealed class ExportService(
    ICalendarRepository calendars, ICalendarItemRepository items, IContactRepository contacts, Core.Calendar.ICalendarFileWriter writer, Model.IContactCardEditor editor, ContactIndexer indexer,
    ComposeFiles files, IStringLocalizer<ExportTexts> texts, TimeProvider clock) : IExportService
{
    private const int PageSize = 500;

    public async Task<ExportFile> ExportCalendarAsync(PrincipalScope scope, Guid calendarId, CancellationToken cancellationToken)
    {
        var calendar = (await calendars.ListAsync(scope, cancellationToken)).FirstOrDefault(calendar => calendar.Id.Value == calendarId) ?? throw new ResourceNotFoundException("calendar");
        await using var others = new LeftOutEntries(files, texts);
        var file = await WriteAsync($"{calendar.Name}.ics", target => writer.WriteAsync(target, calendar.Name, ReadAsync(new(scope.PrincipalId, calendar.AccountId), calendar.Id, cancellationToken),
            raw => others.AddAsync(raw, cancellationToken), cancellationToken));
        return await others.CompleteAsync(file, cancellationToken);
    }

    public async Task<ExportFile> ExportBookAsync(PrincipalScope scope, Guid bookId, CancellationToken cancellationToken)
    {
        var book = (await contacts.ListBooksAsync(scope, cancellationToken)).FirstOrDefault(book => book.Id.Value == bookId) ?? throw new ResourceNotFoundException("address book");
        var account = new AccountScope(scope.PrincipalId, book.AccountId);
        return await WriteAsync($"{book.Listed.Name}.vcf", async target =>
        {
            await using var text = new StreamWriter(target, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true);
            ContactId? last = null;
            while (await contacts.ListTextsAsync(account, book.Id, last, PageSize, cancellationToken) is { Count: > 0 } page)
            {
                foreach (var contact in page)
                {
                    var raw = contact.Raw!.StartsWith("BEGIN:VLIST", StringComparison.OrdinalIgnoreCase) ? await ToCardAsync(scope, account, contact, cancellationToken) : contact.Raw;
                    await text.WriteAsync($"{raw.ReplaceLineEndings("\r\n").TrimEnd()}\r\n".AsMemory(), cancellationToken);
                }

                last = page[^1].Id;
            }
        });
    }

    /// <summary>No other program reads the lists of SOGo. A card names its members by their UID, which are in the same file.</summary>
    private async Task<string> ToCardAsync(PrincipalScope scope, AccountScope account, ContactDto list, CancellationToken cancellationToken)
    {
        var content = indexer.Parse(list.Raw!)!;
        var behind = await contacts.FindMembersAsync(account, [.. content.Members.Select(ContactWriter.ReferenceOf).OfType<string>()], cancellationToken);
        var members = new List<Model.ContactMember>();
        foreach (var member in content.Members)
        {
            var known = ContactWriter.ReferenceOf(member) is { } reference && behind.GetValueOrDefault(reference) is { } found ? await contacts.FindAsync(scope, found.Id, cancellationToken) : null;
            if (known is not null && indexer.Parse(known.Raw!)?.Uid is { } uid)
            {
                members.Add(new(null, null, uid));
            }
            else if (member.Address is not null)
            {
                members.Add(new(member.Address, null, null));
            }
        }

        return editor.CreateList(new(content.Uid ?? list.Id.Value.ToString("D"), content.DisplayName, content.Note, members), Model.ContactListFormat.Card, Model.ContactCardVersion.V3, Instant.FromDateTimeOffset(clock.GetUtcNow()));
    }

    private async IAsyncEnumerable<string> ReadAsync(AccountScope account, CalendarId calendar, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        CalendarItemId? last = null;
        while (await items.ListTextsAsync(account, calendar, last, PageSize, cancellationToken) is { Count: > 0 } page)
        {
            foreach (var item in page)
            {
                yield return item.Raw;
            }

            last = page[^1].Id;
        }
    }

    /// <summary>On the disk, because a calendar of many years is larger than one person should take of the memory.</summary>
    private async Task<ExportFile> WriteAsync(string name, Func<Stream, Task> write)
    {
        var target = files.CreateTemporary();
        try
        {
            await write(target);
            await target.FlushAsync();
            target.Position = 0;
            return new(target, FileNames.Clean(name));
        }
        catch
        {
            await target.DisposeAsync();
            throw;
        }
    }
}
