using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>One change of many messages.</summary>
/// <param name="Type">
/// One of <c>setRead</c>, <c>setFlagged</c>, <c>setPinned</c> (each with <paramref name="Value"/>), <c>move</c>, <c>copy</c> (each with
/// <paramref name="FolderId"/>), <c>archive</c>, <c>delete</c>, <c>markJunk</c>, <c>markNotJunk</c>.
/// </param>
/// <param name="IsPermanent">Delete for good instead of moving to the trash.</param>
public sealed record MessageAction(
    [Required, AllowedValues("setRead", "setFlagged", "setPinned", "move", "copy", "archive", "delete", "markJunk", "markNotJunk")] string Type,
    bool? Value = null,
    Guid? FolderId = null,
    bool IsPermanent = false);
