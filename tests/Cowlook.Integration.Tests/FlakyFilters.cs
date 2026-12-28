using Cowlook.Core.Rules;

namespace Cowlook.Integration.Tests;

/// <summary>The filters of the test mail server, with a cable that can be pulled.</summary>
internal sealed class FlakyFilters(IFilterProviderFactory inner) : IFilterProviderFactory
{
    public bool IsDown { get; set; }

    public FilterProviders Create(FilterAccount account) => inner.Create(account with
    {
        GetCredentialAsync = token => IsDown
            ? throw new FilterException(FilterError.BackendUnavailable, "The mail server is down.")
            : account.GetCredentialAsync(token)
    });
}
