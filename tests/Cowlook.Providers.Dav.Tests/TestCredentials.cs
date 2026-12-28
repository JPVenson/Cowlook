using Cowlook.Core.Providers;

namespace Cowlook.Providers.Dav.Tests;

internal sealed class TestCredentials(string login, string password) : IGroupwareCredentialSource
{
    public GroupwareCredential Current { get; set; } = new(login, password);

    public List<GroupwareCredential> Rejected { get; } = [];

    public ValueTask<GroupwareCredential> GetAsync(CancellationToken cancellationToken) => new(Current);

    public ValueTask ReportRejectedAsync(GroupwareCredential used, CancellationToken cancellationToken)
    {
        Rejected.Add(used);
        return default;
    }
}
