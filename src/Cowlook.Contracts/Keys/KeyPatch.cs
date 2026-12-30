namespace Cowlook.Contracts;

/// <summary>What is missing stays as it is.</summary>
/// <param name="IsConfirmed">The fingerprint was compared with the one its owner has.</param>
/// <param name="IsPublished">Everybody finds this own key by the addresses in <see cref="KeyInfo.PublishableAddresses"/>.</param>
public sealed record KeyPatch(bool? IsConfirmed = null, bool? IsPublished = null);
