using Cowlook.Core.Cryptography;

namespace Cowlook.Server.Services.Keys;

/// <summary>How a message is protected, and who gets which copy of it.</summary>
/// <param name="Recipients">Who gets the message itself.</param>
/// <param name="Hidden">
/// An encrypted message names the key of everybody who can open it, so each hidden recipient gets a copy that names no key but theirs and that
/// of the sender.
/// </param>
internal sealed record SealPlan(SealOptions Options, IReadOnlyList<string> Recipients, IReadOnlyList<(string Address, SealOptions Options)> Hidden);
