using System.Globalization;
using System.Resources;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Services;

/// <param name="language">What the user chose, or <c>auto</c> for the language of the browser.</param>
/// <param name="fallback">Used if the browser asks for a language cowlook does not have.</param>
/// <param name="timeFormat"><c>auto</c>, <c>24h</c> or <c>12h</c>.</param>
/// <param name="dateFormat"><c>auto</c> or a name of <see cref="DateFormats"/>.</param>
internal sealed class MailText(string language, string fallback, string timeFormat = "auto", string dateFormat = "auto")
{
    // Both catalogues travel with the client so switching languages doesn't require a reload.
    private static readonly ResourceManager English = new("Cowlook.Client.Resources.MailResources", typeof(MailText).Assembly);
    private static readonly ResourceManager German = new("Cowlook.Client.Resources.MailResourcesDe", typeof(MailText).Assembly);
    private static readonly ResourceManager SettingsEnglish = new("Cowlook.Client.Resources.SettingsResources", typeof(MailText).Assembly);
    private static readonly ResourceManager SettingsGerman = new("Cowlook.Client.Resources.SettingsResourcesDe", typeof(MailText).Assembly);

    private static readonly ResourceManager ComposeEnglish = new("Cowlook.Client.Resources.ComposeResources", typeof(MailText).Assembly);
    private static readonly ResourceManager ComposeGerman = new("Cowlook.Client.Resources.ComposeResourcesDe", typeof(MailText).Assembly);
    private static readonly ResourceManager RulesEnglish = new("Cowlook.Client.Resources.RuleResources", typeof(MailText).Assembly);
    private static readonly ResourceManager RulesGerman = new("Cowlook.Client.Resources.RuleResourcesDe", typeof(MailText).Assembly);

    private static readonly ResourceManager CalendarEnglish = new("Cowlook.Client.Resources.CalendarResources", typeof(MailText).Assembly);
    private static readonly ResourceManager CalendarGerman = new("Cowlook.Client.Resources.CalendarResourcesDe", typeof(MailText).Assembly);
    private static readonly ResourceManager TasksEnglish = new("Cowlook.Client.Resources.TaskResources", typeof(MailText).Assembly);
    private static readonly ResourceManager TasksGerman = new("Cowlook.Client.Resources.TaskResourcesDe", typeof(MailText).Assembly);
    private static readonly ResourceManager ContactsEnglish = new("Cowlook.Client.Resources.ContactResources", typeof(MailText).Assembly);
    private static readonly ResourceManager ContactsGerman = new("Cowlook.Client.Resources.ContactResourcesDe", typeof(MailText).Assembly);
    private static readonly ResourceManager SharingEnglish = new("Cowlook.Client.Resources.SharingResources", typeof(MailText).Assembly);
    private static readonly ResourceManager SharingGerman = new("Cowlook.Client.Resources.SharingResourcesDe", typeof(MailText).Assembly);

    /// <summary>Of dates in figures. The slashes stand in quotes, because otherwise the language puts its own sign there.</summary>
    public static readonly IReadOnlyList<(string Name, string Pattern)> DateFormats =
        [("iso", "yyyy-MM-dd"), ("dmyDots", "dd.MM.yyyy"), ("dmySlashes", "dd'/'MM'/'yyyy"), ("mdySlashes", "MM'/'dd'/'yyyy")];

    private readonly Dictionary<string, string> found = new(StringComparer.Ordinal);
    private CultureInfo? _culture;

    public bool IsGerman { get; } = (language, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) switch
    {
        ("auto", var browser and ("en" or "de")) => browser == "de",
        ("auto", _) => fallback == "de",
        _ => language == "de"
    };

    /// <summary>Whether this is what the constructor would make of the same values.</summary>
    public bool IsFor(string otherLanguage, string otherFallback, string otherTimeFormat, string otherDateFormat) =>
        (language, fallback, timeFormat, dateFormat) == (otherLanguage, otherFallback, otherTimeFormat, otherDateFormat);

    public string Language => IsGerman ? "de" : "en";

    /// <summary>For every date and time on the screen.</summary>
    public CultureInfo Culture => _culture ??= CreateCulture();

    private CultureInfo CreateCulture()
    {
        var culture = CultureInfo.GetCultureInfo(IsGerman ? "de-DE" : "en-GB");
        if (timeFormat == "auto" && dateFormat == "auto")
        {
            return culture;
        }

        var changed = (CultureInfo)culture.Clone();
        var format = changed.DateTimeFormat;
        format.ShortDatePattern = DateFormats.FirstOrDefault(entry => entry.Name == dateFormat).Pattern ?? format.ShortDatePattern;
        if (timeFormat == "auto")
        {
            return CultureInfo.ReadOnly(changed);
        }

        (format.ShortTimePattern, format.LongTimePattern) = timeFormat == "12h" ? ("h:mm tt", "h:mm:ss tt") : ("HH:mm", "HH:mm:ss");
        if (timeFormat == "12h" && format.AMDesignator.Length == 0)
        {
            (format.AMDesignator, format.PMDesignator) = ("AM", "PM");
        }

        return CultureInfo.ReadOnly(changed);
    }

    /// <summary>
    /// Kept once it was found. Most texts are not in the first catalogue, a search in vain is slow, and a list asks for hundreds of them.
    /// </summary>
    public string this[string key] => found.TryGetValue(key, out var text) ? text : found[key] = Find(key);

    private string Find(string key) =>
        (IsGerman ? German : English).GetString(key, CultureInfo.InvariantCulture)
        ?? (IsGerman ? SettingsGerman : SettingsEnglish).GetString(key, CultureInfo.InvariantCulture)
        ?? (IsGerman ? ComposeGerman : ComposeEnglish).GetString(key, CultureInfo.InvariantCulture)
        ?? (IsGerman ? RulesGerman : RulesEnglish).GetString(key, CultureInfo.InvariantCulture)
        ?? (IsGerman ? CalendarGerman : CalendarEnglish).GetString(key, CultureInfo.InvariantCulture)
        ?? (IsGerman ? TasksGerman : TasksEnglish).GetString(key, CultureInfo.InvariantCulture)
        ?? (IsGerman ? ContactsGerman : ContactsEnglish).GetString(key, CultureInfo.InvariantCulture)
        ?? (IsGerman ? SharingGerman : SharingEnglish).GetString(key, CultureInfo.InvariantCulture)
        ?? throw new MissingManifestResourceException(key);

    /// <summary>What a problem of the API means for somebody who writes a message.</summary>
    public string Problem(string code) => (IsGerman ? ComposeGerman : ComposeEnglish).GetString($"Problem.{code}", CultureInfo.InvariantCulture) ?? this["Problem.other"];

    /// <summary>A result of RFC 8601 in words. Those nobody has thought of are shown as they are.</summary>
    public string CheckResult(string? result) => result switch
    {
        "pass" => this["CheckPass"], "fail" => this["CheckFail"], "softfail" or "neutral" or "policy" => this["CheckUnsure"], null or "none" => this["CheckNone"],
        "temperror" or "permerror" => this["CheckError"], _ => result
    };

    /// <summary>A text with values in it.</summary>
    public string Format(string key, params object?[] values) => string.Format(Culture, this[key], values);

    /// <summary>In groups, because people compare it with their eyes.</summary>
    public static string Fingerprint(string value) => string.Join(' ', value.Chunk(4).Select(group => new string(group)));

    /// <summary>Why a key could not be added, unlocked or saved.</summary>
    /// <param name="code">Of <see cref="ProblemCodes"/>, or empty if there was no answer.</param>
    public string KeyProblem(string code) => this[code is ProblemCodes.PassphraseWrong or ProblemCodes.KeyUnusable or ProblemCodes.LimitExceeded or ProblemCodes.NotFound ? $"Keys.Problem.{code}" : "UpdateError"];

    public string TaskProblem(string code) => (IsGerman ? TasksGerman : TasksEnglish).GetString($"Todo.Problem.{code}", CultureInfo.InvariantCulture) ?? this["Todo.Problem.other"];

    public string ContactProblem(string code) => (IsGerman ? ContactsGerman : ContactsEnglish).GetString($"Person.Problem.{code}", CultureInfo.InvariantCulture) ?? this["Person.Problem.other"];

    /// <param name="person">Whom it was about, if it was about somebody.</param>
    public string SharingProblem(string code, string? person) => string.Format(Culture,
        (IsGerman ? SharingGerman : SharingEnglish).GetString($"Share.problem.{code}", CultureInfo.InvariantCulture) ?? this["Share.problem.other"], person);

    public string FolderName(FolderSummary folder) => folder.Role switch
    {
        "inbox" => this["Inbox"],
        "sent" => this["Sent"],
        "drafts" => this["Drafts"],
        "archive" => this["Archive"],
        "trash" => this["Trash"],
        "junk" => this["Junk"],
        "snoozed" => this["Snoozed"],
        _ => folder is { IsShared: true, Name: "INBOX" } ? this["Inbox"] : folder.Name
    };

    /// <summary>The same with its owner, where a list does not show it. Everybody has an inbox.</summary>
    public string FolderName(FolderSummary folder, IReadOnlyList<FolderSummary> all)
    {
        var top = folder;
        while (folder.IsShared && all.FirstOrDefault(other => other.Id == top.ParentId) is { } above)
        {
            top = above;
        }

        return top == folder ? FolderName(folder) : $"{FolderName(folder)} ({top.Name})";
    }

    /// <summary>The usual five have no name of their own, so that everybody reads them in their language.</summary>
    /// <summary>All messages of a category, wherever they are, as somebody could have typed it.</summary>
    public SavedSearch SearchFor(Category category) => new(Guid.Empty, CategoryName(category), SearchParser.Write(new(Category: category.Keyword), IsGerman));

    public string CategoryName(Category category) => category.Name ?? this[$"Category.{category.Keyword.TrimStart('$')}"];

    /// <summary>A category that is not in the list has no name here, so it is called what it is called at the mail server.</summary>
    public string CategoryName(string keyword, IReadOnlyList<Category> categories) => categories.FirstOrDefault(category => category.Keyword == keyword) is { } category ? CategoryName(category) : keyword;

    /// <summary>Names of a few people, and how many more there are.</summary>
    public string People(IReadOnlyList<MailAddress> people, int count)
    {
        var names = string.Join(", ", people.Select(person => person.Name ?? person.Address));
        return people.Count == 0 ? this["NoRecipients"] : count > people.Count ? $"{names} +{count - people.Count}" : names;
    }

    /// <summary>The time for today, otherwise the date, with the year if it is another one.</summary>
    public string ShortTime(DateTimeOffset time, DateTimeOffset now)
    {
        var local = time.ToLocalTime();
        return local.ToString(local.Date == now.Date ? "t" : local.Date > now.Date.AddDays(-7) ? $"ddd {Culture.DateTimeFormat.ShortTimePattern}" : local.Year == now.Year ? "d MMM" : "d", Culture);
    }

    public string GroupLabel(string key) => key.StartsWith("month:", StringComparison.Ordinal)
        ? DateTime.ParseExact(key["month:".Length..], "yyyy-MM", CultureInfo.InvariantCulture).ToString("MMMM yyyy", Culture)
        : key.StartsWith("from:", StringComparison.Ordinal) ? key.Length > 5 ? key[5..] : this["UnknownSender"]
        : this[$"Group.{key}"];

    public string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => string.Create(Culture, $"{bytes / 1024.0:0} KB"),
        < 1024L * 1024 * 1024 => string.Create(Culture, $"{bytes / 1048576.0:0.0} MB"),
        _ => string.Create(Culture, $"{bytes / 1073741824.0:0.0} GB")
    };

    /// <summary>In per cent. Only all of it is 100, and only nothing is 0, because that is the difference people look for.</summary>
    public string Share(long part, long whole)
    {
        var share = part <= 0 || part >= whole ? (part > 0 ? 1 : 0) : Math.Clamp((double)part / whole, 0.001, 0.999);
        return share.ToString(IsGerman ? "0.#\u00a0%" : "0.#%", Culture);
    }

    public string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Concat(parts.Take(2).Select(part => StringInfo.GetNextTextElement(part))).ToUpper(Culture);
    }
}
