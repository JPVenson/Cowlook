namespace Cowlook.Server.Configuration;

/// <summary>
/// Keys that are designed but not built. Writing one is an error that names the release, so nobody believes it works.
/// </summary>
internal static class LaterKeys
{
    // "*" stands for one level, "**" at the end for everything below.
    private static readonly (string Release, string[] Patterns)[] Catalog =
    [
        ("R1.1", ["Features:Rules", "BackEnds:*:Rules:AllowedRedirectDomains:**", "BackEnds:*:Sieve:Host", "BackEnds:*:Sieve:Port"]),
        ("R1.2", ["Features:Calendar", "BackEnds:*:Dav:BaseUrl", "BackEnds:*:Dav:MaxConcurrentRequests"]),
        ("R3", ["SignIn:OpenIdConnect:**", "BackEnds:*:Graph:**"]),
        ("R2", ["SignIn:**", "Accounts:**", "Retention:AttentionRequiredGrace", "BackEnds:*:Enabled", "BackEnds:*:Domains:**",
            "BackEnds:*:LoginNameFormat", "BackEnds:*:CaseSensitiveLocalPart", "BackEnds:*:RecipientDelimiter", "BackEnds:*:Linkable",
            "BackEnds:*:AcceptPrimaryCredentials", "BackEnds:*:Rules:SpamHeader:**", "BackEnds:*:Credentials:WorkWhileSignedOut",
            "BackEnds:*:Imap:Security", "BackEnds:*:Imap:FolderPaths:**", "BackEnds:*:Imap:ForwardClientAddress",
            "BackEnds:*:Smtp:Security", "BackEnds:*:Smtp:ServerSavesSentCopy", "BackEnds:*:Sieve:Security", "BackEnds:*:Tls:ServerName",
            "BackEnds:*:Tls:Verification", "BackEnds:*:Tls:PinnedSha256:**", "BackEnds:*:SenderGrants:**", "BackEnds:*:Dav:**"]),
        ("after R1", ["Calendar:**", "Send:SendLater:**", "Telemetry:**", "Logging:MaskAddresses", "Audit:AllSends", "Ui:SupportUrl",
            "Ui:Cultures:**", "Ui:BrandColor", "Ui:BrandingDirectory", "Ui:UserDefaults:**", "Features:UserCachePurge",
            "Features:RawRuleEditor", "Features:RunRuleNow", "DataProtection:PreviousCertificateFiles:**", "BackEnds:*:Sync:AlwaysOn",
            "BackEnds:*:TrustedAuthServIds:**", "BackEnds:*:MailHostNames:**", "BackEnds:*:InternalDomains:**", "BackEnds:*:Links:**"])
    ];

    /// <param name="key">Below <c>Cowlook</c>.</param>
    public static string? FindRelease(string key)
    {
        var segments = key.Split(':');
        return Catalog.FirstOrDefault(entry => entry.Patterns.Any(pattern => Matches(pattern.Split(':'), segments))).Release;
    }

    private static bool Matches(string[] pattern, string[] segments)
    {
        for (var index = 0; index < pattern.Length; index++)
        {
            if (pattern[index] == "**")
            {
                return true;
            }

            if (index >= segments.Length
                || (pattern[index] != "*" && !pattern[index].Equals(segments[index], StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }
        }

        return pattern.Length == segments.Length;
    }
}
