namespace Cowlook.Core.Providers;

/// <summary>What the cache holds of one collection. The engine implements it over the store.</summary>
public interface ICachedObjectView
{
    IAsyncEnumerable<CachedObjectVersion> ReadAsync(CancellationToken cancellationToken);
}
