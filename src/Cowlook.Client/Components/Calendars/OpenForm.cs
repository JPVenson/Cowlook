using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Contracts;

namespace Cowlook.Client.Components.Calendars;

/// <summary>The form that lies over the calendar.</summary>
/// <param name="Detail">What is stored, for an existing event.</param>
/// <param name="Failure">Why a shorter way to save it did not work.</param>
public sealed record OpenForm(EventEdit Edit, EventDetail? Detail = null, EventResult? Failure = null);
