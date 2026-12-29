using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>
/// Works out the holidays of a year from the laws of each country. The regions are those of <c>HolidayRegions</c>. When a law changes, a rule here gets
/// its first or last year.
/// </summary>
public static class HolidayCalendar
{
    private static readonly Rule NewYear = Fixed(1, 1, "New Year’s Day", "Neujahr");
    private static readonly Rule Epiphany = Fixed(1, 6, "Epiphany", "Heilige Drei Könige");
    private static readonly Rule MaundyThursday = FromEaster(-3, "Maundy Thursday", "Gründonnerstag");
    private static readonly Rule GoodFriday = FromEaster(-2, "Good Friday", "Karfreitag");
    private static readonly Rule EasterSunday = FromEaster(0, "Easter Sunday", "Ostersonntag");
    private static readonly Rule EasterMonday = FromEaster(1, "Easter Monday", "Ostermontag");
    private static readonly Rule LabourDay = Fixed(5, 1, "Labour Day", "Tag der Arbeit");
    private static readonly Rule Ascension = FromEaster(39, "Ascension Day", "Christi Himmelfahrt");
    private static readonly Rule WhitSunday = FromEaster(49, "Whit Sunday", "Pfingstsonntag");
    private static readonly Rule WhitMonday = FromEaster(50, "Whit Monday", "Pfingstmontag");
    private static readonly Rule CorpusChristi = FromEaster(60, "Corpus Christi", "Fronleichnam");
    private static readonly Rule Assumption = Fixed(8, 15, "Assumption Day", "Mariä Himmelfahrt");
    private static readonly Rule Reformation = Fixed(10, 31, "Reformation Day", "Reformationstag");
    private static readonly Rule AllSaints = Fixed(11, 1, "All Saints’ Day", "Allerheiligen");
    private static readonly Rule Immaculate = Fixed(12, 8, "Immaculate Conception", "Mariä Empfängnis");
    private static readonly Rule Christmas = Fixed(12, 25, "Christmas Day", "1. Weihnachtstag");
    private static readonly Rule SecondChristmas = Fixed(12, 26, "Second Day of Christmas", "2. Weihnachtstag");
    private static readonly Rule StStephen = Fixed(12, 26, "St Stephen’s Day", "Stephanstag");
    private static readonly Rule VictoryDay = Fixed(5, 8, "Victory Day 1945", "Tag des Sieges 1945");
    private static readonly Rule Armistice = Fixed(11, 11, "Armistice Day", "Waffenstillstand 1918");
    private static readonly Rule WomensDay = Fixed(3, 8, "International Women’s Day", "Internationaler Frauentag");

    /// <summary>Saturday between 20 and 26 June, and between 31 October and 6 November.</summary>
    private static readonly Rule Midsummer = new("Midsummer Day", "Mittsommertag", year => OnOrAfter(new(year, 6, 20), IsoDayOfWeek.Saturday));
    private static readonly Rule NordicAllSaints = new("All Saints’ Day", "Allerheiligen", year => OnOrAfter(new(year, 10, 31), IsoDayOfWeek.Saturday));

    private static readonly Rule[] Germany =
        [NewYear, GoodFriday, EasterMonday, LabourDay, Ascension, WhitMonday, Fixed(10, 3, "German Unity Day", "Tag der Deutschen Einheit"), Christmas, SecondChristmas];

    private static readonly Dictionary<string, Rule[]> Rules = new(StringComparer.Ordinal)
    {
        ["de"] = Germany,
        ["de-bw"] = [.. Germany, Epiphany, CorpusChristi, AllSaints],
        ["de-by"] = [.. Germany, Epiphany, CorpusChristi, Fixed(8, 15, "Assumption Day (not everywhere)", "Mariä Himmelfahrt (nicht überall)"), AllSaints],
        ["de-be"] = [.. Germany, WomensDay, Fixed(6, 17, "75 years after 17 June 1953", "75. Jahrestag des 17. Juni 1953") with { First = 2028, Last = 2028 }],
        ["de-bb"] = [.. Germany, EasterSunday, WhitSunday, Reformation],
        ["de-hb"] = [.. Germany, Reformation],
        ["de-hh"] = [.. Germany, Reformation],
        ["de-he"] = [.. Germany, CorpusChristi],
        ["de-mv"] = [.. Germany, WomensDay with { First = 2023 }, Reformation],
        ["de-ni"] = [.. Germany, Reformation],
        ["de-nw"] = [.. Germany, CorpusChristi, AllSaints],
        ["de-rp"] = [.. Germany, CorpusChristi, AllSaints],
        ["de-sl"] = [.. Germany, CorpusChristi, Assumption, AllSaints],
        ["de-sn"] = [.. Germany, Reformation, new("Repentance and Prayer Day", "Buß- und Bettag", year => OnOrAfter(new(year, 11, 16), IsoDayOfWeek.Wednesday))],
        ["de-st"] = [.. Germany, Epiphany, Reformation],
        ["de-sh"] = [.. Germany, Reformation],
        ["de-th"] = [.. Germany, Fixed(9, 20, "World Children’s Day", "Weltkindertag"), Reformation],
        ["at"] =
        [
            NewYear, Epiphany, EasterMonday, Fixed(5, 1, "National Holiday", "Staatsfeiertag"), Ascension, WhitMonday, CorpusChristi, Assumption,
            Fixed(10, 26, "Austrian National Day", "Nationalfeiertag"), AllSaints, Immaculate, Fixed(12, 25, "Christmas Day", "Christtag"), Fixed(12, 26, "St Stephen’s Day", "Stefanitag")
        ],
        ["ch"] = [NewYear, GoodFriday, EasterMonday, Ascension, WhitMonday, Fixed(8, 1, "Swiss National Day", "Bundesfeier"), Fixed(12, 25, "Christmas Day", "Weihnachtstag"), StStephen],
        ["be"] = [NewYear, EasterMonday, LabourDay, Ascension, WhitMonday, Fixed(7, 21, "Belgian National Day", "Belgischer Nationalfeiertag"), Assumption, AllSaints, Armistice, Christmas],
        ["cz"] =
        [
            NewYear, GoodFriday with { First = 2016 }, EasterMonday, LabourDay, VictoryDay, Fixed(7, 5, "Saints Cyril and Methodius", "Kyrill und Method"), Fixed(7, 6, "Jan Hus Day", "Jan-Hus-Tag"),
            Fixed(9, 28, "Czech Statehood Day", "Tag der tschechischen Staatlichkeit"), Fixed(10, 28, "Independence Day 1918", "Tag der Unabhängigkeit 1918"),
            Fixed(11, 17, "Freedom and Democracy Day", "Tag des Kampfes für Freiheit und Demokratie"), Fixed(12, 24, "Christmas Eve", "Heiligabend"), Christmas, SecondChristmas
        ],
        ["dk"] = [NewYear, MaundyThursday, GoodFriday, EasterSunday, EasterMonday, Ascension, WhitSunday, WhitMonday, Christmas, SecondChristmas],
        ["es"] =
        [
            NewYear, Epiphany, GoodFriday, LabourDay, Assumption, Fixed(10, 12, "National Day of Spain", "Spanischer Nationalfeiertag"), AllSaints,
            Fixed(12, 6, "Constitution Day", "Tag der Verfassung"), Immaculate, Christmas
        ],
        ["fi"] = [NewYear, Epiphany, GoodFriday, EasterSunday, EasterMonday, LabourDay, Ascension, WhitSunday, Midsummer, NordicAllSaints, Fixed(12, 6, "Independence Day", "Unabhängigkeitstag"), Christmas, SecondChristmas],
        ["fr"] = [NewYear, EasterMonday, LabourDay, VictoryDay, Ascension, WhitMonday, Fixed(7, 14, "Bastille Day", "Französischer Nationalfeiertag"), Assumption, AllSaints, Armistice, Christmas],
        ["gb-eng"] = [.. British(EasterMonday, LastMonday(8, "Summer Bank Holiday", "Summer Bank Holiday"))],
        ["gb-nir"] =
        [
            .. British(EasterMonday, LastMonday(8, "Summer Bank Holiday", "Summer Bank Holiday")), .. Moved(3, 17, "St Patrick’s Day", "St. Patrick’s Day"),
            .. Moved(7, 12, "Battle of the Boyne", "Schlacht am Boyne")
        ],
        ["gb-sct"] =
        [
            .. British(new("2 January", "2. Januar", year => new(year, 1, 2)), Nth(8, IsoDayOfWeek.Monday, 1, "Summer Bank Holiday", "Summer Bank Holiday")),
            new("2 January (substitute day)", "2. Januar (Ersatztag)", year => new LocalDate(year, 1, 1).DayOfWeek == IsoDayOfWeek.Sunday ? new(year, 1, 3) : SubstituteOfSecond(new(year, 1, 1))), .. Moved(11, 30, "St Andrew’s Day", "St. Andrew’s Day"),
            Fixed(6, 15, "World Cup Bank Holiday", "Feiertag zur Fußball-WM") with { First = 2026, Last = 2026 }
        ],
        ["ie"] =
        [
            NewYear, new("St Brigid’s Day", "St. Brigid’s Day", year => new LocalDate(year, 2, 1) is { DayOfWeek: IsoDayOfWeek.Friday } friday ? friday : OnOrAfter(new(year, 2, 1), IsoDayOfWeek.Monday)) { First = 2023 },
            Fixed(3, 17, "St Patrick’s Day", "St. Patrick’s Day"), EasterMonday, Nth(5, IsoDayOfWeek.Monday, 1, "May Day", "Maifeiertag"), Nth(6, IsoDayOfWeek.Monday, 1, "June Holiday", "Junifeiertag"),
            Nth(8, IsoDayOfWeek.Monday, 1, "August Holiday", "Augustfeiertag"), LastMonday(10, "October Holiday", "Oktoberfeiertag"), Christmas, StStephen
        ],
        ["it"] =
        [
            NewYear, Epiphany, EasterSunday, EasterMonday, Fixed(4, 25, "Liberation Day", "Tag der Befreiung"), LabourDay, Fixed(6, 2, "Republic Day", "Tag der Republik"), Assumption,
            Fixed(10, 4, "St Francis of Assisi", "Franz von Assisi") with { First = 2026 }, AllSaints, Immaculate, Christmas, StStephen
        ],
        ["lu"] =
        [
            NewYear, EasterMonday, LabourDay, Fixed(5, 9, "Europe Day", "Europatag"), Ascension, WhitMonday, Fixed(6, 23, "National Day of Luxembourg", "Luxemburgischer Nationalfeiertag"),
            Assumption, AllSaints, Christmas, StStephen
        ],
        ["nl"] =
        [
            NewYear, EasterSunday, EasterMonday, new("King’s Day", "Königstag", year => new LocalDate(year, 4, 27) is { DayOfWeek: IsoDayOfWeek.Sunday } sunday ? sunday.PlusDays(-1) : new(year, 4, 27)),
            Fixed(5, 5, "Liberation Day", "Tag der Befreiung"), Ascension, WhitSunday, WhitMonday, Christmas, SecondChristmas
        ],
        ["no"] = [NewYear, MaundyThursday, GoodFriday, EasterSunday, EasterMonday, LabourDay, Fixed(5, 17, "Constitution Day", "Tag der Verfassung"), Ascension, WhitSunday, WhitMonday, Christmas, SecondChristmas],
        ["pl"] =
        [
            NewYear, Epiphany, EasterSunday, EasterMonday, LabourDay, Fixed(5, 3, "Constitution Day", "Tag der Verfassung"), WhitSunday, CorpusChristi, Assumption, AllSaints,
            Fixed(11, 11, "Independence Day", "Unabhängigkeitstag"), Fixed(12, 24, "Christmas Eve", "Heiligabend") with { First = 2025 }, Christmas, SecondChristmas
        ],
        ["pt"] =
        [
            NewYear, GoodFriday, EasterSunday, Fixed(4, 25, "Freedom Day", "Tag der Freiheit"), LabourDay, CorpusChristi, Fixed(6, 10, "Portugal Day", "Portugiesischer Nationalfeiertag"), Assumption,
            Fixed(10, 5, "Republic Day", "Tag der Republik"), AllSaints, Fixed(12, 1, "Restoration of Independence", "Wiederherstellung der Unabhängigkeit"), Immaculate, Christmas
        ],
        ["se"] =
        [
            NewYear, Epiphany, GoodFriday, EasterSunday, EasterMonday, LabourDay, Ascension, WhitSunday, Fixed(6, 6, "National Day of Sweden", "Schwedischer Nationalfeiertag"), Midsummer, NordicAllSaints, Christmas,
            SecondChristmas
        ],
        ["us"] =
        [
            .. Observed(1, 1, "New Year’s Day", "Neujahr"), Nth(1, IsoDayOfWeek.Monday, 3, "Martin Luther King Jr. Day", "Martin Luther King Jr. Day"), Nth(2, IsoDayOfWeek.Monday, 3, "Washington’s Birthday", "Washington’s Birthday"),
            LastMonday(5, "Memorial Day", "Memorial Day"), .. Observed(6, 19, "Juneteenth", "Juneteenth"), .. Observed(7, 4, "Independence Day", "Unabhängigkeitstag"),
            Nth(9, IsoDayOfWeek.Monday, 1, "Labor Day", "Labor Day"), Nth(10, IsoDayOfWeek.Monday, 2, "Columbus Day", "Columbus Day"), .. Observed(11, 11, "Veterans Day", "Veterans Day"),
            Nth(11, IsoDayOfWeek.Thursday, 4, "Thanksgiving Day", "Thanksgiving"), .. Observed(12, 25, "Christmas Day", "1. Weihnachtstag")
        ]
    };

    public static IEnumerable<string> Regions => Rules.Keys;

    /// <returns>In the order of the year.</returns>
    public static IReadOnlyList<Holiday> List(string region, int year) => !Rules.TryGetValue(region, out var rules) ? [] :
        [.. rules.Where(rule => year >= rule.First && year <= rule.Last).Select(rule => (rule, Date: rule.Find(year))).Where(found => found.Date is not null)
            .Select(found => new Holiday(found.Date!.Value, found.rule.English, found.rule.German)).OrderBy(holiday => holiday.Date)];

    /// <summary>Gregorian Easter, in the form of Meeus, Jones and Butcher.</summary>
    public static LocalDate Easter(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4, g = (8 * b + 13) / 25, h = (19 * a + b - d - g + 15) % 30;
        int i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451, n = h + l - 7 * m + 114;
        return new(year, n / 31, n % 31 + 1);
    }

    private static Rule Fixed(int month, int day, string english, string german) => new(english, german, year => new(year, month, day));

    private static Rule FromEaster(int days, string english, string german) => new(english, german, year => Easter(year).PlusDays(days));

    private static Rule Nth(int month, IsoDayOfWeek day, int number, string english, string german) => new(english, german, year => OnOrAfter(new(year, month, 7 * number - 6), day));

    private static Rule LastMonday(int month, string english, string german) => new(english, german, year => OnOrAfter(new LocalDate(year, month, 1).PlusMonths(1).PlusDays(-7), IsoDayOfWeek.Monday));

    private static LocalDate OnOrAfter(LocalDate date, IsoDayOfWeek day) => date.PlusDays(((int)day - (int)date.DayOfWeek + 7) % 7);

    /// <summary>What the parts of the United Kingdom have in common. A day at a weekend gets a substitute on the next day that is free.</summary>
    private static IEnumerable<Rule> British(Rule second, Rule summer) =>
    [
        .. Moved(1, 1, "New Year’s Day", "Neujahr"), second, GoodFriday, Nth(5, IsoDayOfWeek.Monday, 1, "Early May Bank Holiday", "Early May Bank Holiday"),
        LastMonday(5, "Spring Bank Holiday", "Spring Bank Holiday"), summer, Christmas, Fixed(12, 26, "Boxing Day", "2. Weihnachtstag"),
        new("Christmas Day (substitute day)", "1. Weihnachtstag (Ersatztag)", year => new LocalDate(year, 12, 25).DayOfWeek is IsoDayOfWeek.Saturday or IsoDayOfWeek.Sunday ? new(year, 12, 27) : null),
        new("Boxing Day (substitute day)", "2. Weihnachtstag (Ersatztag)", year => SubstituteOfSecond(new(year, 12, 25)))
    ];

    /// <summary>
    /// For the second of two holidays in a row. On a Saturday it moves to Monday, on a Sunday to Tuesday, because Monday belongs to the first. When only the first
    /// is at a weekend, that is a Sunday, and one more day follows after both.
    /// </summary>
    private static LocalDate? SubstituteOfSecond(LocalDate first) => first.PlusDays(1).DayOfWeek is IsoDayOfWeek.Saturday or IsoDayOfWeek.Sunday ? first.PlusDays(3) : null;

    /// <summary>The day itself, and the Monday after it if it is at a weekend.</summary>
    private static IEnumerable<Rule> Moved(int month, int day, string english, string german) =>
    [
        Fixed(month, day, english, german),
        new($"{english} (substitute day)", $"{german} (Ersatztag)", year => new LocalDate(year, month, day) is { DayOfWeek: IsoDayOfWeek.Saturday or IsoDayOfWeek.Sunday } date ? OnOrAfter(date, IsoDayOfWeek.Monday) : null)
    ];

    /// <summary>The day itself, and the Friday before or the Monday after it on which offices are closed instead.</summary>
    private static IEnumerable<Rule> Observed(int month, int day, string english, string german) =>
    [
        Fixed(month, day, english, german),
        new($"{english} (observed)", $"{german} (arbeitsfrei)", year => new LocalDate(year, month, day) is var date && date.DayOfWeek == IsoDayOfWeek.Saturday ? date.PlusDays(-1)
            : date.DayOfWeek == IsoDayOfWeek.Sunday ? date.PlusDays(1) : null)
    ];

    private sealed record Rule(string English, string German, Func<int, LocalDate?> Find)
    {
        public int First { get; init; }
        public int Last { get; init; } = int.MaxValue;
    }
}
