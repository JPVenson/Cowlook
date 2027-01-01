using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Configuration;

namespace Cowlook.Server.Configuration;

/// <summary>Phase 4: secrets, certificates and directories of the process that validates.</summary>
internal sealed class FileChecks(
    ICollection<ConfigurationFinding> findings, ConfigurationReader reader, ConfigurationProcess process, bool isDevelopment, TimeProvider clock)
{
    private const int MinTokenLength = 32;
    private static readonly TimeSpan CertificateWarning = TimeSpan.FromDays(30);

    public void Check(CowlookOptions options)
    {
        if (options.BackEnd is { IsMailcow: true } backEnd)
        {
            CheckToken(options.Broker.TokenFile);
            CheckBrokerSecrets(backEnd.Mailcow);
            CheckTrustAnchor($"Cowlook:BackEnds:{backEnd.Id}:Tls:TrustAnchorFile", backEnd.TrustAnchorFile);
        }

        foreach (var server in options.LinkableServers)
        {
            CheckTrustAnchor($"Cowlook:BackEnds:{server.Id}:Tls:TrustAnchorFile", server.TrustAnchorFile);
            if (server.OAuth is { } consent && process != ConfigurationProcess.Broker)
            {
                CheckSecret(consent.ClientSecretFile);
            }
        }

        if (process == ConfigurationProcess.Broker)
        {
            CheckDirectory(BrokerHost.DirectoryOf(options.Storage.RootDirectory));
        }
        else
        {
            CheckSecret(options.Storage.PasswordFile);
            CheckKeyRing(options.KeyRing);
            CheckDirectory(options.Storage.DataDirectory);
            CheckFreeSpace(options.Storage);
            CheckLogo(options.Ui.BrandingDirectory);
        }
    }

    private void CheckToken(SecretFile token)
    {
        if (CheckSecret(token) is { Length: < MinTokenLength })
        {
            reader.Report("CFG401", token.Key, $"the secret must have at least {MinTokenLength} characters");
        }
    }

    private void CheckBrokerSecrets(MailcowOptions mailcow)
    {
        foreach (var secret in new[] { mailcow.ClientSecretFile, mailcow.ApiKeyFile })
        {
            if (process == ConfigurationProcess.Broker)
            {
                CheckSecret(secret);
            }
            else if (SecretReader.TryRead(secret) is not null)
            {
                // The server parses hostile mail. It must not be able to act as an administrator of mailcow (D-102).
                reader.Report("CFG412", secret.Key, $"{secret.Path} belongs into the directory of the broker; the server must not see it");
            }
        }
    }

    private string? CheckSecret(SecretFile secret)
    {
        if (HasError(secret.Key))
        {
            return null;
        }

        var value = SecretReader.TryRead(secret);
        if (value is null)
        {
            reader.Report("CFG400", secret.Key, $"{secret.Path} must be a readable, non-empty file of at most 64 KiB");
        }

        return value;
    }

    private void CheckTrustAnchor(string key, string? path)
    {
        if (path is null || HasError(key))
        {
            return;
        }

        try
        {
            var certificates = new X509Certificate2Collection();
            certificates.ImportFromPemFile(path);
            if (certificates.Count != 0)
            {
                return;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
        {
            // Reported below.
        }

        reader.Report("CFG421", key, $"{path} contains no certificate in PEM format");
    }

    private void CheckKeyRing(KeyRingOptions keyRing)
    {
        CheckDirectory(keyRing.Directory);
        if (keyRing.Certificate is not { } file || HasError(file.Key))
        {
            return;
        }

        var password = keyRing.CertificatePassword is null ? null : CheckSecret(keyRing.CertificatePassword);
        try
        {
            using var certificate = X509CertificateLoader.LoadPkcs12FromFile(file.Path, password);
            if (!certificate.HasPrivateKey)
            {
                reader.Report("CFG421", file.Key, "the certificate has no private key");
            }
            else if (certificate.NotAfter - clock.GetUtcNow().LocalDateTime < CertificateWarning)
            {
                reader.Warn("CFG422", file.Key, $"the certificate ends on {certificate.NotAfter:yyyy-MM-dd}");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
        {
            reader.Report("CFG421", file.Key, "the certificate cannot be loaded; check file and password");
        }
    }

    private void CheckDirectory(string directory)
    {
        if (!IsWritable(directory))
        {
            findings.Add(new(IsError: true, "CFG420", directory, $"must be a directory that user {Environment.UserName} can write", Source: null));
        }
    }

    private void CheckFreeSpace(StorageOptions storage)
    {
        try
        {
            var free = new DriveInfo(storage.DataDirectory).AvailableFreeSpace;
            if (free < storage.MinFreeSpace)
            {
                reader.Warn("CFG435", "Cowlook:Storage:MinFreeSpace", $"only {free >> 30} GiB are free, so nothing will be cached");
            }
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            // A missing directory is reported as CFG420.
        }
    }

    private void CheckLogo(string? directory)
    {
        if (directory is null || HasError(BrandLogo.Key))
        {
            return;
        }

        var (logo, error) = BrandLogo.Read(directory, BrandLogo.Name);
        error ??= BrandLogo.Read(directory, BrandLogo.DarkName).Error;
        if (error is not null)
        {
            reader.Report("CFG423", BrandLogo.Key, error);
        }
        else if (logo is null && reader.Find(BrandLogo.Key) is not null)
        {
            reader.Report("CFG423", BrandLogo.Key, $"{directory} contains neither logo.svg nor logo.png");
        }
        else if (logo is null)
        {
            // Nobody asked for it by name, so it may be a directory for something else.
            reader.Warn("CFG424", BrandLogo.Key, $"{directory} contains neither logo.svg nor logo.png, so the logo of cowlook stays");
        }
    }

    private bool HasError(string key) => findings.Any(finding => finding.IsError && finding.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    private bool IsWritable(string directory)
    {
        try
        {
            if (isDevelopment)
            {
                Directory.CreateDirectory(directory);
            }

            // The file is gone as soon as it is closed.
            using var probe = new FileStream(Path.Combine(directory, $".probe-{Guid.NewGuid():N}"), FileMode.CreateNew,
                FileAccess.Write, FileShare.None, bufferSize: 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
