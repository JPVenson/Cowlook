using Cowlook.Core.Configuration;

namespace Cowlook.Providers.Mailcow.Api;

/// <summary>Reads a secret again when its file has changed, so that replacing it needs no restart.</summary>
internal sealed class SecretFileReader(SecretFile file)
{
    private (DateTime Time, long Length) _stamp;
    private string? _value;

    /// <summary>Raised to a new value whenever the content was read again.</summary>
    public int Version { get; private set; }

    public string Read()
    {
        var info = new FileInfo(file.Path);
        var stamp = info.Exists ? (info.LastWriteTimeUtc, info.Length) : default;
        if (_value is null || stamp != _stamp)
        {
            try
            {
                _value = File.ReadAllText(file.Path).TrimEnd('\n').TrimEnd('\r');
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new MailcowRefusedException($"The file of {file.Key} cannot be read.");
            }

            _stamp = stamp;
            Version++;
        }

        return _value;
    }
}
