using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>One change of many messages.</summary>
/// <param name="Type">
/// One of <c>setRead</c>, <c>setFlagged</c>, <c>setPinned</c> (each with <paramref name="Value"/>), <c>move</c>, <c>copy</c> (each with
/// <paramref name="FolderId"/>), <c>archive</c>, <c>delete</c>, <c>markJunk</c>, <c>markNotJunk</c>,
/// <c>categorize</c> (with <paramref name="Category"/> and <paramref name="Value"/>), <c>snooze</c> (with <paramref name="Until"/>).
/// </param>
/// <param name="Category">Keyword of the label to put on or take off.</param>
/// <param name="Until">When the message comes back to the top of its folder, unread.</param>
/// <param name="IsPermanent">Delete for good instead of moving to the trash.</param>
public sealed record MessageAction(
    [Required, AllowedValues("setRead", "setFlagged", "setPinned", "move", "copy", "archive", "delete", "markJunk", "markNotJunk", "categorize", "snooze")] string Type,
    bool? Value = null,
    Guid? FolderId = null,
    bool IsPermanent = false,
    [RegularExpression("^[$]?[a-z0-9_-]{1,40}$")] string? Category = null,
    DateTimeOffset? Until = null);
