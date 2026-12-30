using System.Net.Http.Json;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpContactRepository(ApiClient api) : IContactRepository
{
    public async Task<IReadOnlyList<AddressBookSummary>> ListBooksAsync(CancellationToken cancellationToken) =>
        (await api.GetAsync(Routes.AddressBooks, CowlookJsonContext.Default.AddressBookListResponse, cancellationToken)).Items;

    public Task<AddressBookSummary> CreateBookAsync(AddressBookCreateRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.AddressBooks, request, CowlookJsonContext.Default.AddressBookCreateRequest, CowlookJsonContext.Default.AddressBookSummary, cancellationToken);

    public Task<AddressBookSummary> ChangeBookAsync(Guid id, AddressBookChangeRequest change, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Patch, $"{Routes.AddressBooks}/{id}", change, CowlookJsonContext.Default.AddressBookChangeRequest, CowlookJsonContext.Default.AddressBookSummary, cancellationToken);

    public Task DeleteBookAsync(Guid id, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Delete, $"{Routes.AddressBooks}/{id}", cancellationToken);

    public Task<ImportResponse> ImportAsync(Guid bookId, byte[] file, int start, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Post,
        $"{Routes.AddressBooks}/{bookId}/{Routes.AddressBookImport}?start={start}", new ByteArrayContent(file) { Headers = { ContentType = new("text/vcard") } }, CowlookJsonContext.Default.ImportResponse, cancellationToken);

    public string GetExportAddress(Guid bookId) => $"/{Routes.ApiPrefix}/{Routes.AddressBooks}/{bookId}/export";

    public Task<ContactWindow> QueryAsync(ContactQuery query, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.ContactWindow, query, CowlookJsonContext.Default.ContactQuery, CowlookJsonContext.Default.ContactWindow, cancellationToken);

    public async Task<IReadOnlyList<ContactPhoto>> ListPhotosAsync(CancellationToken cancellationToken) =>
        (await api.GetAsync(Routes.ContactPhotos, CowlookJsonContext.Default.ContactPhotoList, cancellationToken)).Items;

    public Task<ContactDetail> GetAsync(Guid id, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Contacts}/{id}", CowlookJsonContext.Default.ContactDetail, cancellationToken);

    public Task<ContactDetail> CreateAsync(ContactCreateRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.Contacts, request, CowlookJsonContext.Default.ContactCreateRequest, CowlookJsonContext.Default.ContactDetail, cancellationToken);

    public Task<ContactDetail> ChangeAsync(Guid id, ContactChangeRequest change, string? etag, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Patch, $"{Routes.Contacts}/{id}", JsonContent.Create(change, CowlookJsonContext.Default.ContactChangeRequest), CowlookJsonContext.Default.ContactDetail, cancellationToken, etag);

    public Task MoveAsync(Guid id, ContactMoveRequest request, CancellationToken cancellationToken) =>
        api.PostAsync($"{Routes.Contacts}/{id}/{Routes.ContactMove}", request, CowlookJsonContext.Default.ContactMoveRequest, cancellationToken);

    public async Task<IReadOnlyList<ContactDuplicates>> ListDuplicatesAsync(CancellationToken cancellationToken) =>
        (await api.GetAsync(Routes.ContactDuplicates, CowlookJsonContext.Default.ContactDuplicateList, cancellationToken)).Items;

    public Task<ContactDetail> MergeAsync(Guid id, ContactMergeRequest request, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, $"{Routes.Contacts}/{id}/{Routes.ContactMerge}", request, CowlookJsonContext.Default.ContactMergeRequest, CowlookJsonContext.Default.ContactDetail, cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Delete, $"{Routes.Contacts}/{id}", cancellationToken);
}
