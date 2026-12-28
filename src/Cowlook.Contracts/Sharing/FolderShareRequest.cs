using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>Gives somebody these rights and no others.</summary>
/// <param name="Person">The address of a mailbox of the same mail server, or an entry the folder has already.</param>
/// <param name="Rights">Some of <see cref="FolderRightNames"/>, at least one.</param>
/// <param name="Scope"><c>folder</c>, <c>below</c> for the folder with everything below it, or <c>mailbox</c> for all folders there are now.</param>
public sealed record FolderShareRequest(
    [Required, DisplayText(320)] string Person,
    [Required, ItemCount(11, 1), NoNulls] IReadOnlyList<string> Rights,
    [AllowedValues("folder", "below", "mailbox")] string Scope = "folder");
