using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Lets the server look for DMARC reports in a mailbox.</summary>
/// <param name="Address">Where the reports are sent to. It has to arrive in this mailbox, for example as an alias of it.</param>
/// <param name="AfterReading">What happens to a message whose report was read: <c>keep</c>, <c>markRead</c> or <c>trash</c>.</param>
public sealed record DmarcSetupRequest([Required, StringLength(320, MinimumLength = 3)] string Address, [Required, AllowedValues("keep", "markRead", "trash")] string AfterReading = "keep");
