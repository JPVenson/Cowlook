namespace Cowlook.Server.Configuration;

/// <param name="PublicUrl">The address under which users open cowlook. Never derived from request headers.</param>
public sealed record HostingOptions(Uri PublicUrl)
{
    public string Origin => PublicUrl.GetLeftPart(UriPartial.Authority);

    public bool IsHttps => PublicUrl.Scheme == Uri.UriSchemeHttps;

    internal static HostingOptions Read(IConfiguration configuration, bool requireHttps)
    {
        if (!Uri.TryCreate(configuration["Cowlook:Hosting:PublicUrl"], UriKind.Absolute, out var url)
            || url.Scheme is not ("https" or "http") || url.UserInfo.Length != 0
            || url.AbsolutePath != "/" || url.Query.Length != 0 || url.Fragment.Length != 0)
        {
            throw new ConfigurationFinding("CFG321 Cowlook:Hosting:PublicUrl must be an absolute HTTP(S) origin.");
        }

        var options = new HostingOptions(url);
        return options.IsHttps || !requireHttps ? options
            : throw new ConfigurationFinding("CFG321 Cowlook:Hosting:PublicUrl must use HTTPS outside Development.");
    }
}
