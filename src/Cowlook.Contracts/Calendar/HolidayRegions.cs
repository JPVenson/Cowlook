namespace Cowlook.Contracts;

/// <summary>Where cowlook knows the holidays of. It works them out itself, so nobody has to keep a list of dates up to date.</summary>
public static class HolidayRegions
{
    public static readonly IReadOnlyList<HolidayRegion> All =
    [
        new("de", "Germany (whole country)", "Deutschland (bundesweit)"),
        new("de-bw", "Baden-Württemberg", "Baden-Württemberg"),
        new("de-by", "Bavaria", "Bayern"),
        new("de-be", "Berlin", "Berlin"),
        new("de-bb", "Brandenburg", "Brandenburg"),
        new("de-hb", "Bremen", "Bremen"),
        new("de-hh", "Hamburg", "Hamburg"),
        new("de-he", "Hesse", "Hessen"),
        new("de-mv", "Mecklenburg-Western Pomerania", "Mecklenburg-Vorpommern"),
        new("de-ni", "Lower Saxony", "Niedersachsen"),
        new("de-nw", "North Rhine-Westphalia", "Nordrhein-Westfalen"),
        new("de-rp", "Rhineland-Palatinate", "Rheinland-Pfalz"),
        new("de-sl", "Saarland", "Saarland"),
        new("de-sn", "Saxony", "Sachsen"),
        new("de-st", "Saxony-Anhalt", "Sachsen-Anhalt"),
        new("de-sh", "Schleswig-Holstein", "Schleswig-Holstein"),
        new("de-th", "Thuringia", "Thüringen"),
        new("at", "Austria", "Österreich"),
        new("ch", "Switzerland (most cantons)", "Schweiz (die meisten Kantone)"),
        new("be", "Belgium", "Belgien"),
        new("cz", "Czechia", "Tschechien"),
        new("dk", "Denmark", "Dänemark"),
        new("es", "Spain (whole country)", "Spanien (landesweit)"),
        new("fi", "Finland", "Finnland"),
        new("fr", "France", "Frankreich"),
        new("gb-eng", "England and Wales", "England und Wales"),
        new("gb-nir", "Northern Ireland", "Nordirland"),
        new("gb-sct", "Scotland", "Schottland"),
        new("ie", "Ireland", "Irland"),
        new("it", "Italy", "Italien"),
        new("lu", "Luxembourg", "Luxemburg"),
        new("nl", "Netherlands", "Niederlande"),
        new("no", "Norway", "Norwegen"),
        new("pl", "Poland", "Polen"),
        new("pt", "Portugal", "Portugal"),
        new("se", "Sweden", "Schweden"),
        new("us", "United States (federal)", "Vereinigte Staaten (Bundesfeiertage)")
    ];

    private static readonly Dictionary<string, string> Zones = new(StringComparer.Ordinal)
    {
        ["Europe/Berlin"] = "de", ["Europe/Busingen"] = "de", ["Europe/Vienna"] = "at", ["Europe/Zurich"] = "ch", ["Europe/Brussels"] = "be", ["Europe/Prague"] = "cz", ["Europe/Copenhagen"] = "dk",
        ["Europe/Madrid"] = "es", ["Atlantic/Canary"] = "es", ["Europe/Helsinki"] = "fi", ["Europe/Paris"] = "fr", ["Europe/London"] = "gb-eng", ["Europe/Belfast"] = "gb-nir", ["Europe/Dublin"] = "ie",
        ["Europe/Rome"] = "it", ["Europe/Luxembourg"] = "lu", ["Europe/Amsterdam"] = "nl", ["Europe/Oslo"] = "no", ["Europe/Warsaw"] = "pl", ["Europe/Lisbon"] = "pt", ["Atlantic/Azores"] = "pt",
        ["Europe/Stockholm"] = "se", ["America/New_York"] = "us", ["America/Chicago"] = "us", ["America/Denver"] = "us", ["America/Phoenix"] = "us", ["America/Los_Angeles"] = "us",
        ["America/Anchorage"] = "us", ["Pacific/Honolulu"] = "us"
    };

    /// <summary>The time zone somebody lives in says where they are better than their language.</summary>
    /// <returns>Null for a zone of which no holidays are known.</returns>
    public static HolidayRegion? Suggest(string zone) => Zones.TryGetValue(zone, out var id) ? Find(id) : null;

    public static HolidayRegion? Find(string id) => All.FirstOrDefault(region => region.Id == id);
}
