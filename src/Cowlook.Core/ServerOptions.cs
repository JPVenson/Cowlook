using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Cowlook.Core;

public static class CowlookOptionsValidator
{
    public static void Validate(IConfiguration configuration, IHostEnvironment environment)
    {
        var url = PublicUrl(configuration);
        if (!environment.IsDevelopment() && url.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("CFG321 Cowlook:Hosting:PublicUrl must use HTTPS outside Development.");
        }

        _ = SessionOptions.Read(configuration);
    }

    public static Uri PublicUrl(IConfiguration configuration)
    {
        var value = configuration["Cowlook:Hosting:PublicUrl"];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("https" or "http") || uri.UserInfo.Length != 0
            || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
        {
            throw new InvalidOperationException("CFG321 Cowlook:Hosting:PublicUrl must be an absolute HTTP(S) origin.");
        }

        return uri;
    }
}
