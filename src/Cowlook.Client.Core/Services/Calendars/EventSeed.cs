using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>What the form for a new event begins with, if something else than the calendar asks for one.</summary>
public sealed record EventSeed(string Title, string Description, IReadOnlyList<MailAddress> People);
