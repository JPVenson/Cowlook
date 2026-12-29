namespace Cowlook.Core.Cryptography;

public sealed class KeyException(KeyProblem problem, Exception? inner = null) : Exception($"The key cannot be used: {problem}.", inner)
{
    public KeyProblem Problem { get; } = problem;
}
