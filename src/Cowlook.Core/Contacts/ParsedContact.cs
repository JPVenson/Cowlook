using Cowlook.Core.Calendar;

namespace Cowlook.Core.Contacts;

/// <param name="Contact">Null if nothing could be read.</param>
public sealed record ParsedContact(ParseStatus Status, Contact? Contact);
