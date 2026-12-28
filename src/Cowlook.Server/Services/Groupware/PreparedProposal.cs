using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Another time for a meeting, ready to be sent.</summary>
/// <param name="Attendee">The address under which the person is invited.</param>
/// <param name="Text">The calendar part of the message.</param>
public sealed record PreparedProposal(AccountScope Account, string Attendee, RemoteAddress Organizer, string Text);
