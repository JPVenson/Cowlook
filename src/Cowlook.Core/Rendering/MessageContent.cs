namespace Cowlook.Core.Rendering;

/// <summary>What a message consists of besides its body.</summary>
public sealed record MessageContent
{
    public static MessageContent Empty { get; } = new();

    public IReadOnlyList<MessageAttachment> Attachments { get; init; } = [];

    public InvitationMarker? Invitation { get; init; }

    /// <summary>A label only. The signature is not verified (D-77).</summary>
    public bool IsSigned { get; init; }

    /// <summary>A label only. The content cannot be shown (D-77).</summary>
    public bool IsEncrypted { get; init; }

    /// <summary>The message has more parts than <see cref="RenderingLimits.MaxParts"/>, or could not be read to its end.</summary>
    public bool IsTruncated { get; init; }
}
