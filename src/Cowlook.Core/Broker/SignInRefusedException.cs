namespace Cowlook.Core.Broker;

/// <summary>A sign-in was refused for a reason the person can be told.</summary>
/// <param name="reason">A constant of <see cref="Contracts.SignInReasons"/>.</param>
public sealed class SignInRefusedException(string reason) : Exception($"The sign-in was refused: {reason}.")
{
    public string Reason { get; } = reason;
}
