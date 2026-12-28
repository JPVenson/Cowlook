using NodaTime;

namespace Cowlook.Core.Calendar;

public sealed record ZoneResolution(DateTimeZone Zone, ZoneSource Source);
