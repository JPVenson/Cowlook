using Cowlook.Core.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cowlook.Cryptography;

public static class CryptographyServiceCollectionExtensions
{
    public static IServiceCollection AddCowlookCryptography(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ICertificateAuthorities, SystemCertificateAuthorities>();
        services.AddSingleton<TrustedAuthorities>();
        services.AddSingleton<IKeyLibrary, KeyLibrary>();
        services.AddSingleton<IMessageProtector, MessageProtector>();
        return services;
    }
}
