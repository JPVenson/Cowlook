using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>A day on which most people do not work.</summary>
public sealed record Holiday(LocalDate Date, string English, string German);
