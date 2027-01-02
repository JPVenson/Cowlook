using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Contracts;
using Cowlook.Core.Cryptography;
using Cowlook.Cryptography;
using Cowlook.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>One request for every operation of the API. A new operation fails the contract tests until it has one.</summary>
internal static partial class ApiRequests
{
    private const HttpStatusCode Ok = HttpStatusCode.OK;

    /// <summary>The public half of a key somebody else has.</summary>
    private static readonly byte[] SampleKey = CreateSampleKey();

    public static readonly IReadOnlyDictionary<string, ApiRequest> All = new Dictionary<string, ApiRequest>
    {
        ["getBootstrap"] = new("GET bootstrap"),
        ["getSession"] = new("GET session"),
        ["getAccounts"] = new("GET accounts"),
        ["getBackEnds"] = new("GET back-ends"),
        ["postAccounts"] = new("""POST accounts {"id":"01a2b409-7ef6-7305-877e-000000000007","backendId":"plain","address":"another@example.test","password":"integration-only"}""", Ok),
        ["postAccountPassword"] = new("""POST accounts/{linkedAccountId}/actions/reauthenticate {"password":"integration-only"}""", Ok),
        ["postAccountAuthorize"] = new("""POST accounts/actions/authorize {"backendId":"outlook","accountId":"{outlookAccountId}"}""", Ok),
        ["deleteAccount"] = new("DELETE accounts/{linkedAccountId}", Ok, IgnoresUnknown: true),
        ["getAccountStorage"] = new("GET accounts/{accountId}/storage"),
        ["postAccountSync"] = new("POST accounts/{accountId}/actions/sync", HttpStatusCode.NoContent),
        ["getNewsletters"] = new("GET accounts/{accountId}/newsletters"),
        ["getCleanUps"] = new("GET accounts/{accountId}/clean-ups"),
        ["postCleanUps"] = new("""POST accounts/{accountId}/clean-ups {"folderId":"{folderId}","kind":"older","sender":"ben@example.org","days":30}""", Ok),
        ["deleteCleanUp"] = new("DELETE accounts/{accountId}/clean-ups/{cleanUpId}", Ok, IgnoresUnknown: true),
        ["getDmarc"] = new("GET accounts/{accountId}/dmarc?domain=example.org&days=90"),
        ["putDmarc"] = new("""PUT accounts/{accountId}/dmarc {"address":"dmarc@example.test","afterReading":"keep"}"""),
        ["deleteDmarc"] = new("DELETE accounts/{accountId}/dmarc", HttpStatusCode.NoContent),
        ["getTemporaryAddresses"] = new("GET accounts/{accountId}/temporary-addresses"),
        ["postTemporaryAddresses"] = new("""POST accounts/{accountId}/temporary-addresses {"days":7,"description":"Shop"}""", Ok),
        ["putTemporaryAddress"] = new("""PUT accounts/{accountId}/temporary-addresses/nobody@example.test {"days":7}""", Refusal: HttpStatusCode.NotFound),
        ["deleteTemporaryAddress"] = new("DELETE accounts/{accountId}/temporary-addresses/nobody@example.test", Ok),
        ["getRooms"] = new("GET accounts/{accountId}/rooms"),
        ["getMailFetches"] = new("GET accounts/{accountId}/mail-fetches"),
        ["postMailFetches"] = new("""POST accounts/{accountId}/mail-fetches {"sourceId":1,"userName":"old@example.org","password":"secret","intervalMinutes":60}""", HttpStatusCode.Conflict),
        ["patchMailFetch"] = new("""PATCH accounts/{accountId}/mail-fetches/999 {"isActive":false}""", Refusal: HttpStatusCode.NotFound),
        ["deleteMailFetch"] = new("DELETE accounts/{accountId}/mail-fetches/999", Ok),
        ["getProtection"] = new("GET accounts/{accountId}/protection"),
        ["patchProtection"] = new("""PATCH accounts/{accountId}/protection {"strictness":"strict","sender":{"pattern":"example.org","isTrusted":true}}"""),
        ["getQuarantine"] = new("GET accounts/{accountId}/quarantine"),
        ["getQuarantinePreview"] = new("GET accounts/{accountId}/quarantine/1/preview"),
        ["postQuarantineRelease"] = new("POST accounts/{accountId}/quarantine/1/actions/release", HttpStatusCode.NotFound),
        ["deleteQuarantine"] = new("DELETE accounts/{accountId}/quarantine/3", HttpStatusCode.NoContent),
        ["getStates"] = new("GET states"),
        ["getStream"] = new("GET stream"),
        ["getSettings"] = new("GET settings"),
        ["patchSettings"] = new("""PATCH settings {"appearance":{"theme":"dark"},"mail":{"list":{"density":"compact"}}}""", Ok),
        ["getNotices"] = new("GET session/notices"),
        ["putNotices"] = new("""PUT session/notices {"endpoint":"https://web.push.apple.com/abc","key":"BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4","secret":"BTBZMqHH6r4Tts7J_aSIgg","zone":"Europe/Berlin","language":"en","showsDetails":true}""", Ok),
        ["deleteNotices"] = new("DELETE session/notices", HttpStatusCode.NoContent),
        ["postNoticesTest"] = new("POST session/notices/actions/test", Ok),
        ["postSignOut"] = new("POST session/sign-out", HttpStatusCode.Unauthorized),
        ["getSessions"] = new("GET sessions"),
        ["deleteSession"] = new("DELETE sessions/{sessionId}", HttpStatusCode.Unauthorized),
        ["postEndAllSessions"] = new("POST sessions/actions/end-all", HttpStatusCode.Unauthorized, IsSessionOver: true),
        ["postClientErrors"] = new("POST diagnostics/client-errors {}", HttpStatusCode.NoContent),
        ["getFolders"] = new("GET folders?accountId={accountId}"),
        ["postFolders"] = new("""POST folders {"accountId":"{accountId}","parentId":"{parentId}","name":"New"}""", Ok),
        ["patchFolder"] = new("""PATCH folders/{folderId} {"name":"Renamed","parentId":"{parentId}"}""", Ok),
        ["postFolderOrder"] = new("""POST folders/actions/arrange {"folderIds":["{folderId}"]}""", HttpStatusCode.NoContent),
        ["deleteFolder"] = new("DELETE folders/{folderId}?parentId={parentId}", HttpStatusCode.NoContent, IgnoresUnknown: true),
        ["postFolderEmpty"] = new("POST folders/{inboxId}/actions/empty", Ok),
        ["postFolderMarkAllRead"] = new("POST folders/{inboxId}/actions/mark-all-read", Ok),
        ["postFolderUndoMarkAllRead"] = new("POST folders/{inboxId}/actions/undo-mark-all-read?undoId=3f0f4a52-6c8e-4c53-9d5e-0c5f2f8a9b11", Refusal: HttpStatusCode.NotFound),
        ["getFolderExportCheck"] = new("GET folders/{inboxId}/export-check"),
        ["getFolderShares"] = new("GET folders/{inboxId}/shares"),
        ["putFolderShares"] = new("""PUT folders/{inboxId}/shares {"person":"ben@example.test","rights":["see","read"]}""", Ok),
        ["deleteFolderShares"] = new("DELETE folders/{inboxId}/shares?person=ben@example.test", Ok),
        ["getCalendarShares"] = new("GET calendars/{calendarId}/sharing", Refusal: HttpStatusCode.UnprocessableEntity),
        ["putCalendarShares"] = new("""PUT calendars/{calendarId}/sharing {"person":"ben@example.test","normal":"read","private":"busy","confidential":"busy"}""", Refusal: HttpStatusCode.UnprocessableEntity),
        ["deleteCalendarShares"] = new("DELETE calendars/{calendarId}/sharing?person=ben@example.test", Refusal: HttpStatusCode.UnprocessableEntity),
        ["getCalendarPublication"] = new("GET calendars/{calendarId}/publication"),
        ["putCalendarPublication"] = new("""PUT calendars/{calendarId}/publication {"detail":"titles"}""", Ok),
        ["deleteCalendarPublication"] = new("DELETE calendars/{calendarId}/publication", HttpStatusCode.NoContent),
        ["getSharedCalendars"] = new("GET shared-calendars?accountId={accountId}&owner=ben@example.test", Refusal: HttpStatusCode.UnprocessableEntity),
        ["postBusyTimes"] = new("""POST busy-times/query {"accountId":"{accountId}","people":["ben@example.test"],"from":"2026-12-28","to":"2026-12-30","zone":"Europe/Berlin"}""", Refusal: HttpStatusCode.UnprocessableEntity),
        ["postSharedCalendars"] = new("""POST shared-calendars {"accountId":"{accountId}","owner":"ben@example.test","key":"personal"}""", Refusal: HttpStatusCode.UnprocessableEntity),
        ["postMessageWindow"] = new("""POST messages/query {"scope":{"folderIds":["{inboxId}"]}}"""),
        ["postMessageCount"] = new("""POST messages/count {"lists":[{"scope":{"folderIds":["{inboxId}"]},"filter":{"isUnread":true}}]}""", IgnoresUnknown: true),
        ["postMessageList"] = new("""POST messages/get {"ids":["{messageId}"]}""", IgnoresUnknown: true),
        ["getMessage"] = new("GET messages/{messageId}"),
        ["getMessageBody"] = new("GET messages/{messageId}/body"),
        ["getMessageHeaders"] = new("GET messages/{messageId}/headers"),
        ["getAttachedMessage"] = new("GET messages/{messageId}/parts/9/message", Refusal: HttpStatusCode.NotFound),
        ["getAttachedContacts"] = new("GET messages/{messageId}/parts/9/attached-contacts", Refusal: HttpStatusCode.NotFound),
        ["getAttachmentText"] = new("GET messages/{messageId}/parts/9/text", Refusal: HttpStatusCode.NotFound),
        ["getDrafts"] = new("GET drafts"),
        ["postDrafts"] = new("""POST drafts {"mode":"new","accountId":"{accountId}","attachedMessageIds":["{messageId}"],"eventId":"{eventId}"}""", Ok),
        ["getDraft"] = new("GET drafts/{draftId}"),
        ["putDraft"] = new("""PUT drafts/{draftId} {"from":{"name":null,"address":"me@example.test"},"to":[],"cc":[],"bcc":[],"subject":"Changed","html":"<p>x</p>","accountId":"{accountId}"}""", Ok),
        ["postTextPictures"] = new("""POST texts/actions/show-pictures {"addresses":["https://example.org/logo.png"]}""", Ok),
        ["postTextClean"] = new("""POST texts/actions/clean {"html":"<p onclick=x>x</p>","draftId":"{draftId}"}""", Ok),
        ["deleteDraft"] = new("DELETE drafts/{draftId}", HttpStatusCode.NoContent, IgnoresUnknown: true),
        ["postDraftAttachments"] = new("POST drafts/{draftId}/attachments?name=a.txt&inline=false hello", Ok, IsFile: true),
        ["deleteDraftAttachment"] = new("DELETE drafts/{draftId}/attachments/{attachmentId}", HttpStatusCode.NoContent, IgnoresUnknown: true),
        ["postDraftAttachMessages"] = new("""POST drafts/{draftId}/actions/attach-messages {"messageIds":["{messageId}"]}""", Ok),
        ["postDraftStoreCopy"] = new("POST drafts/{draftId}/actions/store-copy", HttpStatusCode.NoContent, IgnoresUnknown: true),
        ["postDraftSend"] = new("""POST drafts/{writtenDraftId}/actions/send {"etag":"\"2\"","undoSeconds":60}""", Ok),
        ["getOutbox"] = new("GET outbox"),
        ["postOutboxCancel"] = new("POST outbox/{operationId}/actions/cancel", Ok),
        ["postOutboxReschedule"] = new("""POST outbox/{operationId}/actions/reschedule {"sendAt":"2027-12-01T08:00:00Z"}""", Ok),
        ["postOutboxStoreCopy"] = new("POST outbox/{operationId}/actions/store-sent-copy", Ok),
        ["postOutboxResolve"] = new("""POST outbox/{unknownOperationId}/actions/resolve {"decision":"returnToDraft"}""", HttpStatusCode.Conflict),
        ["getSenders"] = new("GET senders"),
        ["postSenderCheck"] = new("""POST senders/actions/check {"accountId":"{accountId}","address":"other@example.test"}""", Ok),
        ["putIdentities"] = new("""PUT identities {"id":"{identityId}","accountId":"{accountId}","address":"alias@example.test","displayName":"New","signatureForNew":"{signatureId}","signatureForReply":"{signatureId}","sentFolder":"{folderId}"}""", Ok, IgnoresUnknown: true),
        ["deleteIdentity"] = new("DELETE identities/{identityId}", Ok, IgnoresUnknown: true),
        ["putSignatures"] = new("""PUT signatures {"id":"{signatureId}","accountId":"{accountId}","name":"New","html":"<p>New</p>"}""", Ok, IgnoresUnknown: true),
        ["postSignaturePictures"] = new("POST signatures/pictures?name=logo.png GIF89a hello", Ok, IsFile: true),
        ["deleteSignature"] = new("DELETE signatures/{signatureId}", Ok, IgnoresUnknown: true),
        ["getPeople"] = new("GET people?q=ben"),
        ["deletePerson"] = new("DELETE people/ben@example.org", HttpStatusCode.NoContent),
        ["postMessageReceipt"] = new("""POST messages/{messageId}/actions/answer-receipt {"send":false}""", HttpStatusCode.NoContent),
        ["postMessageUnsubscribe"] = new("POST messages/{messageId}/actions/unsubscribe", Refusal: HttpStatusCode.UnprocessableEntity),
        ["getCategories"] = new("GET categories"),
        ["putCategories"] = new("""PUT categories {"items":[{"keyword":"team","name":"Team","color":"#0F6CBD"}]}""", Ok),
        ["getKeys"] = new("GET keys"),
        ["postKeys"] = new($$"""POST keys {"file":"{{Convert.ToBase64String(SampleKey)}}"}""", Ok),
        ["postKeyCreate"] = new("""POST keys/actions/create {"name":"Ann","address":"ann@example.org","passphrase":"correct horse"}""", Ok),
        ["postKeyCheck"] = new("""POST keys/query {"from":"own@example.org","recipients":["ann@example.org"]}"""),
        ["postKeyFromMessage"] = new("""POST keys/actions/from-message {"messageId":"{messageId}"}""", Refusal: HttpStatusCode.UnprocessableEntity),
        ["postKeyLookUp"] = new("""POST keys/actions/look-up {"address":"ann@localhost"}""", Refusal: HttpStatusCode.NotFound),
        ["getKeyPublic"] = new("GET keys/{keyId}/public"),
        ["postKeyUnlock"] = new("""POST keys/{keyId}/actions/unlock {"passphrase":"correct horse"}""", Ok),
        ["postKeyLock"] = new("POST keys/{keyId}/actions/lock", Ok, IgnoresUnknown: true),
        ["postKeyExport"] = new("""POST keys/{keyId}/actions/export {"passphrase":"correct horse"}""", Ok),
        ["patchKey"] = new("""PATCH keys/{keyId} {"isConfirmed":true}""", Ok),
        ["deleteKey"] = new("DELETE keys/{keyId}", Ok, IgnoresUnknown: true),
        ["getTrustedSenders"] = new("GET trusted-senders"),
        ["postTrustedSenders"] = new("""POST trusted-senders {"address":"ben@example.org"}""", Ok),
        ["deleteTrustedSenders"] = new("DELETE trusted-senders", HttpStatusCode.NoContent),
        ["deleteTrustedSender"] = new("DELETE trusted-senders/ben@example.org", Ok),
        ["getRules"] = new("GET accounts/{accountId}/rules"),
        ["putRules"] = new("""
            PUT accounts/{accountId}/rules {"items":[{"name":"New","enabled":true,"match":"all","conditions":[{"type":"all"}],"exceptions":[],"actions":[{"type":"moveToFolder","folderId":"{folderId}"}],"stopProcessing":true}]}
            """, Ok, IfMatch: "*", ValidatedId: "folderId"),
        ["getRuleScript"] = new("GET accounts/{accountId}/rules/script", Refusal: HttpStatusCode.NotFound),
        ["postRuleMatches"] = new("""POST accounts/{accountId}/rules/actions/match {"ruleId":"01a2bc99-0000-7000-8000-000000000001","folderId":"{folderId}"}""", Refusal: HttpStatusCode.NotFound),
        ["postRuleTakeOver"] = new("""POST accounts/{accountId}/rules/actions/take-over {"scriptRevision":"none"}""", HttpStatusCode.PreconditionFailed),
        ["postSogoImportPreview"] = new("""POST accounts/{accountId}/sogo-import/actions/preview {"settings":{"SOGoSieveFilters":[]}}""", Ok),
        ["postSogoImport"] = new("""POST accounts/{accountId}/sogo-import {"version":"none","takesFilters":false,"signatures":["a@example.test"],"settings":{"SOGoMailIdentities":[{"email":"a@example.test","signature":"A"}]}}""", Ok),
        ["postRuleRelease"] = new("POST accounts/{accountId}/rules/actions/release", IfMatch: "*", Refusal: HttpStatusCode.NotFound),
        ["postRuleRestore"] = new("POST accounts/{accountId}/rules/actions/restore", IfMatch: "*", Refusal: HttpStatusCode.NotFound),
        ["getAutomaticReply"] = new("GET accounts/{accountId}/auto-reply"),
        ["putAutomaticReply"] = new("""PUT accounts/{accountId}/auto-reply {"mode":"alwaysEnabled","text":"Away"}""", Ok, IfMatch: "*"),
        ["getForwarding"] = new("GET accounts/{accountId}/forwarding"),
        ["putForwarding"] = new("""PUT accounts/{accountId}/forwarding {"enabled":true,"addresses":["else@example.org"]}""", Ok, IfMatch: "*"),
        ["getThread"] = new("GET threads/{threadId}"),
        ["postMessageBatch"] = new("""POST messages/batch {"target":{"messageIds":["{messageId}"],"sourceFolderId":"{inboxId}"},"action":{"type":"archive"}}""", Ok, IgnoresUnknown: true),
        ["getCalendars"] = new("GET calendars"),
        ["postCalendars"] = new("""POST calendars {"id":"01a2b409-7ef6-7305-877e-000000000001","accountId":"{accountId}","name":"New"}""", Ok),
        ["patchCalendar"] = new("""PATCH calendars/{calendarId} {"name":"Renamed","color":"#107C10","isVisible":false}""", Ok),
        ["deleteCalendar"] = new("DELETE calendars/{calendarId}", HttpStatusCode.NotFound),
        ["postCalendarSources"] = new($$"""
            POST calendar-sources {"id":"01a2b409-7ef6-7305-877e-000000000007","accountId":"{accountId}","kind":"server","address":"{{DavServer.Current.BaseUrl}}","userName":"{{DavServer.Stranger}}","password":"any"}
            """, Ok),
        ["patchCalendarSource"] = new("""PATCH calendar-sources/{calendarSourceId} {"password":"other"}""", Ok),
        ["deleteCalendarSource"] = new("DELETE calendar-sources/{calendarSourceId}", HttpStatusCode.NotFound),
        ["postCalendarImport"] = new("POST calendars/{calendarId}/actions/import?zone=UTC BEGIN:VCALENDAR\r\nVERSION:2.0\r\nEND:VCALENDAR\r\n", Ok, IsFile: true),
        ["postFolderImport"] = new("POST folders/{inboxId}/actions/import-messages Subject: Imported\r\nMessage-ID: <imported@example.org>\r\n\r\nHello\r\n", Ok, IsFile: true),
        ["postAddressBookImport"] = new("POST address-books/{addressBookId}/actions/import-contacts BEGIN:VCARD\r\nVERSION:3.0\r\nUID:imported\r\nFN:Ann\r\nEND:VCARD\r\n", Ok, IsFile: true),
        ["postCalendarRefresh"] = new("POST calendars/actions/refresh", Ok),
        ["postEventWindow"] = new("""POST events/query {"start":"2027-01-01T00:00:00Z","end":"2027-02-01T00:00:00Z","zone":"Europe/Berlin","calendarIds":["{calendarId}"]}"""),
        ["postEventSearch"] = new("""POST events/search {"text":"meeting","zone":"Europe/Berlin"}"""),
        ["getEvent"] = new("GET events/{eventId}?zone=UTC"),
        ["postEvents"] = new("""
            POST events {"id":"01a2b409-7ef6-7305-877e-000000000002","calendarId":"{calendarId}","zone":"UTC","event":{"title":"New","start":{"kind":"date","date":"2027-01-05"},"end":{"kind":"date","date":"2027-01-06"}}}
            """, Ok),
        ["patchEvent"] = new("""PATCH events/{eventId} {"zone":"UTC","newEventId":"01a2b409-7ef6-7305-877e-000000000003","set":{"title":"Renamed","location":""}}""", Ok),
        ["deleteEvent"] = new("DELETE events/{eventId}?scope=all", HttpStatusCode.NotFound),
        ["postEventMove"] = new("""POST events/{eventId}/actions/move-event {"calendarId":"{otherCalendarId}","newId":"01a2b409-7ef6-7305-877e-000000000032","zone":"Europe/Berlin"}""", HttpStatusCode.NoContent),
        ["postEventRespond"] = new("""POST events/{invitedEventId}/actions/respond {"response":"accepted","zone":"UTC"}""", Ok),
        ["getInvitation"] = new("GET messages/{invitationMessageId}/invitation?zone=UTC"),
        ["postInvitationRespond"] = new("""POST messages/{invitationMessageId}/invitation/actions/respond {"response":"tentative","zone":"UTC","calendarId":"{calendarId}"}""", Ok),
        ["postInvitationApply"] = new("""POST messages/{invitationMessageId}/invitation/actions/apply {"change":"add","zone":"UTC","calendarId":"{calendarId}"}""", Ok),
        ["getReminders"] = new("GET reminders?zone=UTC"),
        ["postReminderSnooze"] = new("""POST reminders/actions/snooze {"reminderIds":["unknown"],"minutes":5}""", HttpStatusCode.NoContent),
        ["postReminderDismiss"] = new("""POST reminders/actions/dismiss {"reminderIds":["unknown"]}""", HttpStatusCode.NoContent),
        ["getTaskLists"] = new("GET task-lists?today=2026-12-28"),
        ["postTaskWindow"] = new("""POST tasks/query {"today":"2026-12-28","calendarIds":["{calendarId}"]}"""),
        ["getTask"] = new("GET tasks/{taskId}"),
        ["postTasks"] = new("""POST tasks {"id":"01a2b409-7ef6-7305-877e-000000000004","calendarId":"{calendarId}","task":{"title":"New","myDay":"2026-12-28"}}""", Ok),
        ["patchTask"] = new("""PATCH tasks/{taskId} {"title":"Renamed","steps":[{"title":"One"}],"sortOrder":2}""", Ok),
        ["postTaskComplete"] = new("POST tasks/{taskId}/actions/complete {}", Ok),
        ["postTaskReopen"] = new("POST tasks/{taskId}/actions/reopen {}", Ok),
        ["postTaskOrder"] = new("""POST tasks/actions/arrange {"tasks":[{"taskId":"{taskId}","sortOrder":3}]}""", HttpStatusCode.NoContent),
        ["postTaskMove"] = new("""POST tasks/{taskId}/actions/move-task {"calendarId":"{otherCalendarId}","newId":"01a2b409-7ef6-7305-877e-000000000033"}""", HttpStatusCode.NoContent),
        ["deleteTask"] = new("DELETE tasks/{taskId}", HttpStatusCode.NotFound),
        ["getAddressBooks"] = new("GET address-books"),
        ["postAddressBooks"] = new("""POST address-books {"id":"01a2b409-7ef6-7305-877e-000000000006","accountId":"{accountId}","name":"New"}""", Ok),
        ["patchAddressBook"] = new("""PATCH address-books/{addressBookId} {"name":"Renamed","isDefault":true}""", Ok),
        ["deleteAddressBook"] = new("DELETE address-books/{otherAddressBookId}", HttpStatusCode.NotFound),
        ["getAddressBookShares"] = new("GET address-books/{addressBookId}/access", Refusal: HttpStatusCode.UnprocessableEntity),
        ["putAddressBookShares"] = new("""PUT address-books/{addressBookId}/access {"person":"ben@example.test"}""", Refusal: HttpStatusCode.UnprocessableEntity),
        ["deleteAddressBookShares"] = new("DELETE address-books/{addressBookId}/access?person=ben@example.test", Refusal: HttpStatusCode.UnprocessableEntity),
        ["getSharedAddressBooks"] = new("GET shared-address-books?accountId={accountId}&owner=ben@example.test", Refusal: HttpStatusCode.UnprocessableEntity),
        ["postSharedAddressBooks"] = new("""POST shared-address-books {"accountId":"{accountId}","owner":"ben@example.test","key":"personal"}""", Refusal: HttpStatusCode.UnprocessableEntity),
        ["postContactWindow"] = new("""POST contacts/query {"addressBookIds":["{addressBookId}"]}"""),
        ["getContactPhotos"] = new("GET contact-photos"),
        ["getContact"] = new("GET contacts/{contactId}"),
        ["postContacts"] = new("""POST contacts {"id":"01a2b409-7ef6-7305-877e-000000000005","addressBookId":"{addressBookId}","contact":{"name":{"given":"New","family":"Person"}}}""", Ok),
        ["patchContact"] = new("""PATCH contacts/{contactId} {"company":"Renamed"}""", Ok),
        ["getContactDuplicates"] = new("GET contact-duplicates"),
        ["postContactMerge"] = new("""POST contacts/{contactId}/actions/merge {"contactIds":["01a2b409-7ef6-7305-877e-000000000005"]}""", Ok),
        ["postContactMove"] = new("""POST contacts/{contactId}/actions/move-contact {"addressBookId":"{addressBookId}","newId":"01a2b409-7ef6-7305-877e-000000000031"}""", HttpStatusCode.NoContent),
        ["deleteContact"] = new("DELETE contacts/{contactId}", HttpStatusCode.NotFound)
    };

    /// <summary>Whether a request needs calendars, which take longer to fill.</summary>
    public static bool NeedsCalendars(ApiRequest request) => CalendarPlaceholder().IsMatch(request.Text);

    /// <summary>Fills the calendars and address books of a user, as another program does it, and adds an invitation by mail.</summary>
    public static async Task<Dictionary<string, Guid>> FillCalendarsAsync(CowlookServer server, TestUser user, HttpClient browser)
    {
        var token = TestContext.Current.CancellationToken;
        await CalendarSamples.FillAsync(user.Address, "event", "task", "contact");
        await CalendarSamples.CreateCalendarAsync(user.Address, "other");
        await DavServer.Current.PutAsync(user.Address, $"{user.Address}/private/invited.ics",
            CalendarSamples.Event("invited", "Private invitation", lines: ["ORGANIZER:mailto:ben@example.org", $"ATTENDEE;PARTSTAT=NEEDS-ACTION:mailto:{user.Address}"]));
        await user.DeliverAsync(server, "Archive", Invitations.Letter("REQUEST", user.Address, "mailed", "Private meeting"));
        await user.SynchronizeCalendarsAsync(server);
        var added = new CalendarSourceCreateRequest(Guid.CreateVersion7(), user.Account.AccountId.Value, "server", DavServer.Current.BaseUrl.AbsoluteUri, null, DavServer.Stranger, "any");
        using (var answer = await browser.PostAsJsonAsync($"{Routes.ApiPrefix}/{Routes.CalendarSources}", added, CowlookJsonContext.Default.CalendarSourceCreateRequest, token))
        {
            answer.EnsureSuccessStatusCode();
        }

        var book = Guid.CreateVersion7();
        using (var answer = await browser.PostAsJsonAsync($"{Routes.ApiPrefix}/{Routes.AddressBooks}", new(book, user.Account.AccountId.Value, "Others"), CowlookJsonContext.Default.AddressBookCreateRequest, token))
        {
            answer.EnsureSuccessStatusCode();
        }

        await user.SynchronizeCalendarsAsync(server);
        return await server.Services.InScopeAsync(user.Scope, async services =>
        {
            var database = services.GetRequiredService<CowlookDbContext>();
            var items = await database.CalendarObjects.AsNoTracking().ToListAsync(token);
            var calendars = await database.Calendars.AsNoTracking().ToListAsync(token);
            var contact = await database.Contacts.AsNoTracking().SingleAsync(token);
            return new Dictionary<string, Guid>
            {
                ["calendarId"] = calendars.Single(calendar => calendar.Name == "private").Id,
                ["otherCalendarId"] = calendars.Single(calendar => calendar.Name == "other").Id,
                ["calendarSourceId"] = added.Id,
                ["eventId"] = items.Single(item => item.Uid == "event").Id,
                ["invitedEventId"] = items.Single(item => item.Uid == "invited").Id,
                ["taskId"] = items.Single(item => item.Uid == "task").Id,
                ["addressBookId"] = contact.AddressBookId,
                ["otherAddressBookId"] = book,
                ["contactId"] = contact.Id,
                ["invitationMessageId"] = (await database.Messages.AsNoTracking().SingleAsync(message => message.InvitationMethod == "REQUEST", token)).Id
            };
        });
    }

    public static IEnumerable<string> IdsOf(ApiRequest request) => Placeholder().Matches(request.Text).Select(match => match.Groups[1].Value).Distinct();

    public static HttpRequestMessage Create(ApiRequest request, Func<string, Guid> idOf)
    {
        var parts = Placeholder().Replace(request.Text, match => idOf(match.Groups[1].Value).ToString()).Split(' ', 3);
        var message = new HttpRequestMessage(new(parts[0]), $"{Routes.ApiPrefix}/{parts[1]}")
        {
            Content = parts.Length != 3 ? null : request.IsFile ? new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(parts[2])) : HttpAssertions.Json(parts[2])
        };
        if (request.IfMatch is not null)
        {
            message.Headers.TryAddWithoutValidation("If-Match", request.IfMatch);
        }

        return message;
    }

    public static string FillPath(string path) => AnyPlaceholder().Replace(path, name => name.Value is "{itemId}" or "{fetchId}" ? "1" : Guid.CreateVersion7().ToString());

    /// <summary>Ids that belong to the user of a browser, by the name requests give them.</summary>
    public static async Task<Dictionary<string, Guid>> ReadIdsAsync(HttpClient browser)
    {
        var token = TestContext.Current.CancellationToken;
        var folders = (await browser.GetFromJsonAsync("api/v1/folders", CowlookJsonContext.Default.FolderListResponse, token))!.Items;
        var inbox = folders.Single(folder => folder.Role == "inbox");
        using var created = await browser.PostAsJsonAsync("api/v1/folders", new(inbox.AccountId, folders.Single(folder => folder.Role == "archive").Id, "Own"), CowlookJsonContext.Default.FolderCreateRequest, token);
        created.EnsureSuccessStatusCode();
        var own = (await created.Content.ReadFromJsonAsync(CowlookJsonContext.Default.FolderSummary, token))!;
        using var response = await browser.PostAsJsonAsync($"{Routes.ApiPrefix}/{Routes.MessageWindow}", new MessageQuery(new([inbox.Id])), CowlookJsonContext.Default.MessageQuery, token);
        var message = (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.MessageWindow, token))!.Items[0].Message;
        var draft = await CreateDraftAsync();
        using var file = new ByteArrayContent([1, 2, 3]);
        var attachment = await ReadAsync(browser.PostAsync($"api/v1/drafts/{draft.Id}/attachments?name=own.bin&inline=false", file, token), CowlookJsonContext.Default.DraftAttachment);

        // Later than any run of the tests takes, however busy the machine is.
        var waiting = await SendAsync(await SaveAsync("ann@example.org"), undoSeconds: 0, DateTimeOffset.UtcNow.AddHours(1));
        var unknown = await SendAsync(await SaveAsync("ann@broken.test"), undoSeconds: 0);
        for (var attempt = 0; attempt < 100 && unknown.State != "unknown"; attempt++)
        {
            await Task.Delay(100, token);
            unknown = (await browser.GetFromJsonAsync("api/v1/outbox", CowlookJsonContext.Default.OutboxList, token))!.Items.Single(item => item.Id == unknown.Id);
        }

        await ReadAsync(browser.PutAsJsonAsync("api/v1/signatures", new(null, inbox.AccountId, "Own", "<p>Own</p>"), CowlookJsonContext.Default.SignatureRequest, token), CowlookJsonContext.Default.SenderOptions);
        var keys = await ReadAsync(browser.PostAsJsonAsync("api/v1/keys/actions/create", new("Own", "own@example.org", "correct horse"), CowlookJsonContext.Default.KeyCreateRequest, token), CowlookJsonContext.Default.KeyList);
        var cleanUps = await ReadAsync(browser.PostAsJsonAsync($"api/v1/accounts/{inbox.AccountId}/clean-ups", new(own.Id, "older", "nobody@example.org"), CowlookJsonContext.Default.CleanUpRequest, token), CowlookJsonContext.Default.CleanUpList);
        var linked = new AccountLinkRequest(Guid.CreateVersion7(), "plain", $"{Guid.NewGuid():N}@example.test", MailServer.Password);
        await ReadAsync(browser.PostAsJsonAsync("api/v1/accounts", linked, CowlookJsonContext.Default.AccountLinkRequest, token), CowlookJsonContext.Default.AccountListResponse);
        var address = $"{Guid.NewGuid():N}@example.test";
        var away = await ReadAsync(browser.PostAsJsonAsync("api/v1/accounts/actions/authorize", new("outlook"), CowlookJsonContext.Default.AccountAuthorizeRequest, token), CowlookJsonContext.Default.AccountAuthorizeResponse);
        (await browser.GetAsync(new Uri(IdentityServer.Current.Agree(away.RedirectUrl, address)).PathAndQuery, token)).Dispose();
        var outlook = (await browser.GetFromJsonAsync("api/v1/accounts", CowlookJsonContext.Default.AccountListResponse, token))!.Items.Single(account => account.Address == address);
        var options = await ReadAsync(browser.PutAsJsonAsync("api/v1/identities", new(null, inbox.AccountId, "alias@example.test"), CowlookJsonContext.Default.IdentityRequest, token), CowlookJsonContext.Default.SenderOptions);
        var sessions = (await browser.GetFromJsonAsync("api/v1/sessions", CowlookJsonContext.Default.SessionList, token))!.Items;
        return new()
        {
            ["accountId"] = inbox.AccountId,
            ["sessionId"] = sessions.Single(session => session.IsCurrent).Id,
            ["linkedAccountId"] = linked.Id,
            ["outlookAccountId"] = outlook.Id,
            ["inboxId"] = inbox.Id,
            ["parentId"] = folders.Single(folder => folder.Role == "archive").Id,
            ["folderId"] = own.Id,
            ["messageId"] = message.Id,
            ["draftId"] = draft.Id,
            ["writtenDraftId"] = (await SaveAsync("ann@example.org")).Id,
            ["attachmentId"] = attachment.Id,
            ["operationId"] = waiting.Id,
            ["unknownOperationId"] = unknown.Id,
            ["identityId"] = options.Identities.Single(identity => identity.Origin == "user").Id!.Value,
            ["signatureId"] = options.Signatures[0].Id,
            ["keyId"] = keys.Items.Single(key => key.IsOwn).Id,
            ["cleanUpId"] = cleanUps.Items[0].Id,
            ["threadId"] = message.ThreadId
        };

        Task<Draft> CreateDraftAsync() => ReadAsync(browser.PostAsJsonAsync("api/v1/drafts", new("new"), CowlookJsonContext.Default.DraftSeed, token), CowlookJsonContext.Default.Draft);

        async Task<Draft> SaveAsync(string recipient)
        {
            var created = await CreateDraftAsync();
            return await ReadAsync(browser.PutAsJsonAsync($"api/v1/drafts/{created.Id}", new(created.From, [new(null, recipient)], [], [], "Own", ""), CowlookJsonContext.Default.DraftContent, token), CowlookJsonContext.Default.Draft);
        }

        Task<OutboxItem> SendAsync(Draft written, int undoSeconds, DateTimeOffset? sendAt = null) => ReadAsync(
            browser.PostAsJsonAsync($"api/v1/drafts/{written.Id}/actions/send", new(written.Etag, undoSeconds, sendAt), CowlookJsonContext.Default.SendRequest, token), CowlookJsonContext.Default.OutboxItem);
    }

    private static byte[] CreateSampleKey()
    {
        using var services = new ServiceCollection().AddCowlookCryptography().BuildServiceProvider();
        return services.GetRequiredService<IKeyLibrary>().Create("Ben", "ben@example.org", DateTimeOffset.UtcNow, null).Description.PublicData.ToArray();
    }

    private static async Task<T> ReadAsync<T>(Task<HttpResponseMessage> request, JsonTypeInfo<T> type)
    {
        using var response = await request;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync(type, TestContext.Current.CancellationToken))!;
    }

    [GeneratedRegex(@"\{(calendar|otherCalendar|calendarSource|event|invitedEvent|task|addressBook|otherAddressBook|contact|invitationMessage)Id\}")]
    private static partial Regex CalendarPlaceholder();

    [GeneratedRegex(@"\{([a-zA-Z]+Id)\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex AnyPlaceholder();
}
