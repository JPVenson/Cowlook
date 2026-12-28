using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpSenderRepository(ApiClient api) : ISenderRepository
{
    public Task<SenderOptions> GetAsync(CancellationToken cancellationToken) => api.GetAsync(Routes.Senders, CowlookJsonContext.Default.SenderOptions, cancellationToken);

    public Task<SenderVerdict> CheckAsync(Guid accountId, string address, bool isAgain, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Post, Routes.SenderCheck, new(accountId, address, isAgain), CowlookJsonContext.Default.SenderCheck, CowlookJsonContext.Default.SenderVerdict, cancellationToken);

    public Task<SenderOptions> PutIdentityAsync(IdentityRequest identity, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Put, Routes.Identities, identity, CowlookJsonContext.Default.IdentityRequest, CowlookJsonContext.Default.SenderOptions, cancellationToken);

    public Task<SenderOptions> DeleteIdentityAsync(Guid id, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{Routes.Identities}/{id}", body: null, CowlookJsonContext.Default.SenderOptions, cancellationToken);

    public Task<SenderOptions> PutSignatureAsync(SignatureRequest signature, CancellationToken cancellationToken) => api.SendAsync(
        HttpMethod.Put, Routes.Signatures, signature, CowlookJsonContext.Default.SignatureRequest, CowlookJsonContext.Default.SenderOptions, cancellationToken);

    public Task<SenderOptions> DeleteSignatureAsync(Guid id, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{Routes.Signatures}/{id}", body: null, CowlookJsonContext.Default.SenderOptions, cancellationToken);

    public async Task<IReadOnlyList<MailAddress>> FindPeopleAsync(string text, CancellationToken cancellationToken) =>
        (await api.GetAsync($"{Routes.People}?q={Uri.EscapeDataString(text)}", CowlookJsonContext.Default.PeopleList, cancellationToken)).Items;

    public Task ForgetPersonAsync(string address, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{Routes.People}/{Uri.EscapeDataString(address)}", cancellationToken);
}
