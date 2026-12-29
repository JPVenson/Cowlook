namespace Cowlook.Core.Broker;

/// <summary>A message mailcow has held back.</summary>
/// <param name="Sender">Of the envelope. Nobody has checked it.</param>
/// <param name="Score">Of the spam filter.</param>
/// <param name="IsRejected">False if a copy lies in the folder for junk as well.</param>
public sealed record QuarantinedMessage(int Id, string? Sender, string? Subject, DateTimeOffset HeldAt, double Score, bool IsRejected, bool HasVirus);
