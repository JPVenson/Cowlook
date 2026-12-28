namespace Cowlook.Core.Rendering;

/// <summary>The message has a calendar part with a method. Nothing of the part was read (D-111).</summary>
public sealed record InvitationMarker(string PartId, InvitationKind Kind);
