namespace Cowlook.Core.Rules;

public interface IFilterProviderFactory
{
    /// <summary>
    /// Creates the providers of one account without connecting. Keep them as long as the account is active: they let one
    /// operation at a time through.
    /// </summary>
    FilterProviders Create(FilterAccount account);
}
