using Cowlook.Core.Contacts;

namespace Cowlook.Providers.Dav.Protocol;

/// <summary>
/// What is known about a kind of server (architecture/09, 4.5). It is data: a difference between servers is a value here and
/// no condition on a name elsewhere.
/// </summary>
internal sealed record DavProfile
{
    /// <summary>The addresses follow from the mailbox address, so nothing has to be discovered.</summary>
    public required bool HasFixedLayout { get; init; }

    /// <summary>The change tokens of RFC 6578 are reliable. Otherwise versions are compared.</summary>
    public required bool TrustsSyncTokens { get; init; }

    /// <summary><c>If-None-Match: *</c> prevents that an existing resource is replaced.</summary>
    public required bool HonoursCreateCondition { get; init; }

    /// <summary>
    /// <c>If-Match</c> with a version prevents that a resource somebody deleted is created again. A changed resource is
    /// recognised by every server.
    /// </summary>
    public required bool HonoursUpdateConditionOfDeleted { get; init; }

    /// <summary><c>If-Match</c> prevents that a changed resource is deleted.</summary>
    public required bool HonoursDeleteCondition { get; init; }

    /// <summary>
    /// A resource that is deleted and created again starts with the same version. The time of the last change tells them apart.
    /// The collection tag has to be such a time in seconds.
    /// </summary>
    public required bool RepeatsVersions { get; init; }

    /// <summary>
    /// A 409 without a DAV condition means that the UID is taken, or that somebody cannot be invited and the text says who.
    /// </summary>
    public required bool HasBareConflicts { get; init; }

    public required bool KeepsFloatingTimes { get; init; }

    /// <summary>The server sends the mail about meetings.</summary>
    public required bool SendsMeetingMail { get; init; }

    /// <summary>Colours have a fourth byte for the opacity.</summary>
    public required bool HasColorsWithAlpha { get; init; }

    /// <summary>People share calendars by the requests of SOGo.</summary>
    public required bool HasSogoSharing { get; init; }

    public required ContactListFormat ListFormat { get; init; }

    /// <summary>The version contacts are written in.</summary>
    public required ContactCardVersion CardVersion { get; init; }

    /// <summary>Contacts of another version would be damaged by the server.</summary>
    public required bool RefusesOtherCardVersions { get; init; }

    /// <summary>
    /// SOGo 5.12, observed on 2026-12-27. Its tokens are seconds and never invalid (D-25).
    /// </summary>
    public static readonly DavProfile Sogo = new()
    {
        HasFixedLayout = true,
        TrustsSyncTokens = false,
        HonoursCreateCondition = false,
        HonoursUpdateConditionOfDeleted = false,
        HonoursDeleteCondition = false,
        RepeatsVersions = true,
        HasBareConflicts = true,
        KeepsFloatingTimes = false,
        SendsMeetingMail = true,
        HasColorsWithAlpha = true,
        HasSogoSharing = true,
        ListFormat = ContactListFormat.SogoList,
        CardVersion = ContactCardVersion.V3,
        RefusesOtherCardVersions = true
    };

    public static readonly DavProfile Generic = new()
    {
        HasFixedLayout = false,
        TrustsSyncTokens = true,
        HonoursCreateCondition = true,
        HonoursUpdateConditionOfDeleted = true,
        HonoursDeleteCondition = true,
        RepeatsVersions = false,
        HasBareConflicts = false,
        KeepsFloatingTimes = true,
        SendsMeetingMail = false,
        HasColorsWithAlpha = false,
        HasSogoSharing = false,
        ListFormat = ContactListFormat.Card,
        CardVersion = ContactCardVersion.V3,
        RefusesOtherCardVersions = false
    };

    public static DavProfile For(DavDialect dialect) => dialect == DavDialect.Sogo ? Sogo : Generic;
}
