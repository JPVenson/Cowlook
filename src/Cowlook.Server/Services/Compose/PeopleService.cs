using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Compose;

internal sealed class PeopleService(IPeopleRepository people) : IPeopleService
{
    private const int Limit = 8;

    public async Task<IReadOnlyList<MailAddress>> FindAsync(PrincipalScope scope, string text, CancellationToken cancellationToken) =>
        text.Trim() is { Length: > 0 and <= 100 } wanted ? (await people.FindAsync(scope, wanted, Limit, cancellationToken)).ToAddresses() : [];

    public Task ForgetAsync(PrincipalScope scope, string address, CancellationToken cancellationToken) => people.ForgetAsync(scope, address, cancellationToken);
}
