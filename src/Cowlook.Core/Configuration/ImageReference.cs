using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Cowlook.Core.Configuration;

/// <summary>Where a container image lies, without a tag, written as in a Compose file.</summary>
/// <param name="Registry">Host, with a port if it is not the usual one.</param>
/// <param name="Repository">For example <c>owner/cowlook</c>.</param>
public sealed partial record ImageReference(string Registry, string Repository)
{
    private const string DockerHub = "docker.io";

    /// <summary>The registry's API. Docker Hub has it at another host than the one in the name.</summary>
    public Uri Address => new($"https://{(Registry == DockerHub ? "registry-1.docker.io" : Registry)}/");

    /// <summary>Reads a name as Docker does: without a host it is an image of Docker Hub.</summary>
    public static bool TryParse(string text, [NotNullWhen(true)] out ImageReference? image)
    {
        var slash = text.IndexOf('/', StringComparison.Ordinal);
        var first = slash < 0 ? "" : text[..slash];
        var hasRegistry = first.Contains('.', StringComparison.Ordinal) || first.Contains(':', StringComparison.Ordinal) || first == "localhost";
        var (registry, repository) = hasRegistry ? (first, text[(slash + 1)..]) : (DockerHub, slash < 0 ? $"library/{text}" : text);
        image = RegistryPattern().IsMatch(registry) && RepositoryPattern().IsMatch(repository) ? new(registry, repository) : null;
        return image is not null;
    }

    public override string ToString() => $"{Registry}/{Repository}";

    [GeneratedRegex(@"^[a-z0-9]([a-z0-9.-]*[a-z0-9])?(:[0-9]{1,5})?\z")]
    private static partial Regex RegistryPattern();

    [GeneratedRegex(@"^[a-z0-9]+([._-]+[a-z0-9]+)*(/[a-z0-9]+([._-]+[a-z0-9]+)*)*\z", RegexOptions.NonBacktracking)]
    private static partial Regex RepositoryPattern();
}
