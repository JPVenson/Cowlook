using System.Globalization;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Recurrence;
using Cowlook.Providers.Dav.Text;
using NodaTime;

namespace Cowlook.Providers.Dav.Calendars;

/// <summary>One edit of one calendar object: the single item or series, and its exceptions.</summary>
internal sealed class SeriesEditor
{
    private static readonly string[] RecurrenceProperties = ["RRULE", "RDATE", "EXDATE", "EXRULE"];

    /// <summary>When an event takes place, and nothing more.</summary>
    private static readonly string[] TimeProperties = ["UID", "DTSTAMP", "SEQUENCE", "DTSTART", "DTEND", "DURATION", "RECURRENCE-ID", "TRANSP", "STATUS", .. RecurrenceProperties];

    /// <summary>What says something about a person and is nobody else's business.</summary>
    private static readonly string[] PersonalProperties = ["ORGANIZER", "ATTENDEE", "CATEGORIES", "CLASS", "PRIORITY", "CONTACT", "COMMENT", "REQUEST-STATUS"];

    /// <summary>What an organiser has to know about the event for which another time is suggested.</summary>
    private static readonly string[] ProposalProperties = ["UID", "RECURRENCE-ID", "SEQUENCE", "SUMMARY", "LOCATION", "ORGANIZER", "DTSTART", "DTEND", "DURATION"];

    // Counting the occurrences of a long series for a division may take more steps than drawing a month.
    private static readonly ExpansionLimits Limits = new(20_000, 1_000, TimeSpan.FromSeconds(1));

    private readonly ContentDocument _document;
    private readonly ContentComponent _calendar;
    private readonly ITimeZoneCatalog _catalog;
    private readonly RecurrenceExpander _expander;
    private readonly EditContext _context;
    private readonly ZoneTable _zones;
    private readonly List<Override> _exceptions = [];
    private readonly bool _isNew;

    private ContentComponent? _main;
    private CalendarItem? _item;

    /// <param name="emptyItem">The item of a new object, which has nothing to be read yet.</param>
    private SeriesEditor(
        ContentDocument document, bool isNew, ContentComponent? emptyItem, ITimeZoneCatalog catalog, RecurrenceExpander expander,
        EditContext context)
    {
        _isNew = isNew;
        _document = document;
        _catalog = catalog;
        _expander = expander;
        _context = context;
        _calendar = document.Root.Components.FirstOrDefault(component => component.Name == "VCALENDAR")
            ?? throw new CalendarEditException(CalendarEditProblem.Unreadable);
        _zones = new(_calendar, catalog);
        if (emptyItem is null)
        {
            ReadItems();
        }
        else
        {
            _main = emptyItem;
        }
    }

    public static SeriesEditor Open(string raw, ITimeZoneCatalog catalog, RecurrenceExpander expander, EditContext context)
    {
        var document = ContentDocument.Read(raw, ParseLimits.Stored, out _)
            ?? throw new CalendarEditException(CalendarEditProblem.Unreadable);
        return new(document, isNew: false, emptyItem: null, catalog, expander, context);
    }

    /// <summary>Makes an object with one empty item.</summary>
    public static SeriesEditor Create(
        string itemName, string uid, ITimeZoneCatalog catalog, RecurrenceExpander expander, EditContext context)
    {
        var calendar = CreateCalendar();
        var item = new ContentComponent(itemName);
        item.Add(ContentLine.CreateText("UID", uid));
        item.Add(ContentLine.Create("CREATED", CalendarValues.FormatInstant(context.Now)));
        calendar.Add(item);
        return new(ContentDocument.Create(calendar), isNew: true, item, catalog, expander, context);
    }

    public string Write() => _document.Write();

    /// <summary>Changes the single item or the whole series.</summary>
    public void Update(ItemPatch patch, ExceptionHandling exceptions)
    {
        var main = _main ?? throw new CalendarEditException(CalendarEditProblem.RecurrenceUnsupported);
        var oldItem = _item;
        var oldRule = ReadRule();
        var oldStart = oldItem?.AnchorStart;
        if (main.FindAll("RRULE").Skip(1).Any() && (patch.Start is not null || patch.Recurrence is not null))
        {
            throw new CalendarEditException(CalendarEditProblem.RecurrenceUnsupported);
        }

        var isRelevant = Writer(main).Apply(patch, oldItem, _context);
        var newStart = _zones.ReadTime(main.Find("DTSTART")) ?? _zones.ReadTime(main.Find("DUE"));
        var isMoved = oldStart is not null && (newStart is null || !ItemWriter.IsSame(oldStart, newStart));
        if (patch.Recurrence is { Value: null })
        {
            isRelevant |= RemoveRecurrence(main);
        }
        else
        {
            isRelevant |= UpdateRule(main, patch.Recurrence?.Value, oldItem, oldRule, newStart, isMoved, exceptions);
        }

        if (main.HasChanges())
        {
            Stamp(main, isRelevant && !_isNew);
        }

        Refresh();
    }

    public void UpdateOccurrence(string key, ItemPatch patch)
    {
        if (patch.Recurrence is not null)
        {
            throw new ArgumentException("A single occurrence has no recurrence.", nameof(patch));
        }

        if (FindException(key) is { } known)
        {
            var isRelevant = Writer(known.Component).Apply(patch, known.Item, _context);
            if (known.Component.HasChanges())
            {
                Stamp(known.Component, isRelevant);
            }
        }
        else
        {
            var (component, before) = CreateException(FindOccurrence(key));
            var item = ItemReader.Read(component, _zones)!;
            var isRelevant = Writer(component).Apply(patch, item, _context);
            if (!HaveSameText(before, component))
            {
                Stamp(component, isRelevant);
                _calendar.InsertAfter(_calendar.Components.LastOrDefault(CalendarObject.IsItem), component);
            }
        }

        Refresh();
    }

    /// <returns>False if nothing is left.</returns>
    public bool DeleteOccurrence(string key)
    {
        var exception = FindException(key);
        if (exception is not null)
        {
            _calendar.Remove(exception.Component);
        }

        if (_main is not null && TryFindOccurrence(key) is { } occurrence)
        {
            var anchor = _main.FindAll("EXDATE").LastOrDefault() ?? _main.Find("RRULE");
            _main.InsertAfter(anchor, CreateLineLikeStart("EXDATE", occurrence));
            Stamp(_main, isRelevant: true);
        }
        else if (exception is null)
        {
            throw new CalendarEditException(CalendarEditProblem.OccurrenceNotFound);
        }

        Refresh();
        return HasOccurrences();
    }

    /// <summary>Ends the series before an occurrence.</summary>
    /// <returns>False if nothing is left.</returns>
    public bool EndBefore(string key)
    {
        var occurrence = FindSplitPoint(key);
        if (occurrence.CoarseInstant <= _item!.AnchorStart!.CoarseInstant)
        {
            return false;
        }

        var main = _main!;
        if (main.Find("RRULE") is { } line && ReadRule() is { } rule && HasRuleMatches(occurrence, ruleText: line.Value))
        {
            // Otherwise the rule has ended already and only an extra date is cut off.
            main.Replace(line, line.WithValue(rule.Count is null
                ? RecurrenceRule.SetPart(line.Value, "UNTIL", PatternMapper.FormatUntil(Before(occurrence)))
                : RecurrenceRule.SetPart(line.Value, "COUNT", Format(CountBefore(rule, occurrence)))));
        }

        KeepDates(main, time => time.CoarseInstant < occurrence.CoarseInstant);
        KeepExceptions(original => original.CoarseInstant < occurrence.CoarseInstant);
        Stamp(main, isRelevant: true);
        Refresh();
        return HasOccurrences();
    }

    /// <summary>Makes a new series from the given occurrence on. This one stays as it is.</summary>
    public SeriesEditor CopyFrom(string key, string newUid)
    {
        var occurrence = FindSplitPoint(key);
        if (occurrence.CoarseInstant <= _item!.AnchorStart!.CoarseInstant)
        {
            throw new CalendarEditException(CalendarEditProblem.IsFirstOccurrence);
        }

        var calendar = CreateCalendar();
        foreach (var zone in _calendar.Components.Where(component => component.Name == "VTIMEZONE"))
        {
            calendar.Add(zone.Clone());
        }

        var main = _main!.Clone();
        MoveTo(main, occurrence);
        if (main.Find("RRULE") is { } line && ReadRule() is { } rule)
        {
            if (!HasRuleMatches(occurrence, line.Value))
            {
                main.Remove(line);
            }
            else if (!IsRuleMatch(occurrence, line.Value))
            {
                // An extra date in the middle of the series would change what the rule means.
                throw new CalendarEditException(CalendarEditProblem.RecurrenceUnsupported);
            }
            else if (rule.Count is { } count)
            {
                main.Replace(line, line.WithValue(RecurrenceRule.SetPart(line.Value, "COUNT", Format(count - CountBefore(rule, occurrence)))));
            }
        }

        KeepDates(main, time => time.CoarseInstant > occurrence.CoarseInstant);
        foreach (var component in _exceptions
            .Where(exception => exception.Original.CoarseInstant > occurrence.CoarseInstant)
            .Select(exception => exception.Component.Clone()).Prepend(main))
        {
            component.Set(ContentLine.CreateText("UID", newUid));
            component.Set(ContentLine.Create("CREATED", CalendarValues.FormatInstant(_context.Now)));
            component.RemoveAll("SEQUENCE");
            ResetResponses(component);
            Stamp(component, isRelevant: false);
            calendar.Add(component);
        }

        return new(ContentDocument.Create(calendar), isNew: true, emptyItem: null, _catalog, _expander, _context);
    }

    public void SetResponse(string? key, string address, ResponseStatus response)
    {
        var isFound = false;
        foreach (var component in ComponentsFor(key))
        {
            foreach (var line in component.FindAll("ATTENDEE").Where(line => IsOf(line, address)).ToList())
            {
                isFound = true;
                RemoveDelegates(component, address);
                var answered = line.WithoutParameter("DELEGATED-TO").WithParameter("PARTSTAT", response == ResponseStatus.NeedsAction ? "NEEDS-ACTION" : response.ToString().ToUpperInvariant());
                if (!ReferenceEquals(answered, line))
                {
                    component.Replace(line, response == ResponseStatus.NeedsAction ? answered : answered.WithoutParameter("RSVP"));

                    // DTSTAMP stays: with SEQUENCE it tells which message of the organiser is stored here.
                    component.Set(ContentLine.Create("LAST-MODIFIED", CalendarValues.FormatInstant(_context.Now)));
                }
            }
        }

        if (!isFound)
        {
            throw new CalendarEditException(CalendarEditProblem.AttendeeNotFound);
        }
    }

    /// <summary>The own line names the delegate, and the line of the delegate says who has sent them. Nothing else changes.</summary>
    public void SendDelegate(string? key, string address, AttendeeDraft person)
    {
        var isFound = false;
        foreach (var component in ComponentsFor(key))
        {
            if (component.FindAll("ATTENDEE").FirstOrDefault(line => IsOf(line, address)) is not { } mine)
            {
                continue;
            }

            isFound = true;
            RemoveDelegates(component, address);
            component.Replace(mine, mine.WithParameter("PARTSTAT", "DELEGATED").WithParameter("DELEGATED-TO", ItemWriter.FormatAddress(person.Address)).WithoutParameter("RSVP"));
            foreach (var line in component.FindAll("ATTENDEE").Where(line => IsOf(line, person.Address)).ToList())
            {
                component.Remove(line);
            }

            List<ContentParameter> parameters =
            [
                .. string.IsNullOrWhiteSpace(person.Name) ? Array.Empty<ContentParameter>() : [ContentParameter.Create("CN", person.Name)],
                ContentParameter.Create("ROLE", mine.Parameter("ROLE") ?? "REQ-PARTICIPANT"), ContentParameter.Create("PARTSTAT", "NEEDS-ACTION"), ContentParameter.Create("RSVP", "TRUE"),
                ContentParameter.Create("DELEGATED-FROM", ItemWriter.FormatAddress(address))
            ];
            component.Add(ContentLine.Create("ATTENDEE", ItemWriter.FormatAddress(person.Address), parameters));
            component.Set(ContentLine.Create("LAST-MODIFIED", CalendarValues.FormatInstant(_context.Now)));
        }

        if (!isFound)
        {
            throw new CalendarEditException(CalendarEditProblem.AttendeeNotFound);
        }
    }

    private static bool IsOf(ContentLine line, string address) => string.Equals(ItemReader.ReadAddress(line.Value), address, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whoever was sent before does not have to go any more.</summary>
    private static void RemoveDelegates(ContentComponent component, string address)
    {
        foreach (var line in component.FindAll("ATTENDEE").Where(line => line.Parameter("DELEGATED-FROM") is { } from && string.Equals(ItemReader.ReadAddress(from), address, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            component.Remove(line);
        }
    }

    /// <summary>What an answer is about: everything, or one occurrence, which gets lines of its own if it has none.</summary>
    private List<ContentComponent> ComponentsFor(string? key)
    {
        if (key is null)
        {
            return [.. _exceptions.Select(exception => exception.Component).Prepend(_main).OfType<ContentComponent>()];
        }

        if (FindException(key) is { } known)
        {
            return [known.Component];
        }

        var (component, _) = CreateException(FindOccurrence(key));
        _calendar.InsertAfter(_calendar.Components.LastOrDefault(CalendarObject.IsItem), component);
        return [component];
    }

    /// <summary>Leaves nothing but the suggestion of an attendee. The number of the version stays, because it says what is answered.</summary>
    public void Propose(string? key, string address, ItemPatch times)
    {
        var target = key is null ? _main ?? _exceptions.FirstOrDefault()?.Component ?? throw new CalendarEditException(CalendarEditProblem.Unreadable)
            : FindException(key) is { } known ? known.Component : CreateException(FindOccurrence(key)).Component;
        var before = new[] { ("X-MS-OLK-ORIGINALSTART", target.Find("DTSTART")), ("X-MS-OLK-ORIGINALEND", target.Find("DTEND")) };
        var me = target.FindAll("ATTENDEE").FirstOrDefault(line => string.Equals(ItemReader.ReadAddress(line.Value), address, StringComparison.OrdinalIgnoreCase))
            ?? throw new CalendarEditException(CalendarEditProblem.AttendeeNotFound);
        Writer(target).Apply(times, ItemReader.Read(target, _zones), _context);

        var proposal = new ContentComponent(target.Name);
        foreach (var line in target.Lines.Where(line => ProposalProperties.Contains(line.Name) || (key is null && RecurrenceProperties.Contains(line.Name))))
        {
            proposal.Add(line);
        }

        proposal.Add(ContentLine.Create("DTSTAMP", CalendarValues.FormatInstant(_context.Now)));
        proposal.Add(me.WithParameter("PARTSTAT", "TENTATIVE").WithoutParameter("RSVP"));
        foreach (var (name, line) in before.Where(entry => entry.Item2 is not null))
        {
            // Outlook shows the old time beside the new one if it finds it here.
            proposal.Add(ContentLine.Create(name, line!.Value, line.Parameters));
        }

        _calendar.Components.Where(CalendarObject.IsItem).ToList().ForEach(_calendar.Remove);
        _calendar.Lines.Where(line => line.Name != "VERSION").ToList().ForEach(_calendar.Remove);
        _calendar.Set(ContentLine.Create("PRODID", CalendarObject.ProductId));
        _calendar.Set(ContentLine.Create("METHOD", "COUNTER"));
        var used = proposal.Lines.Select(line => line.Parameter("TZID")).OfType<string>().ToHashSet(StringComparer.Ordinal);
        _calendar.Components.Where(component => component.Name == "VTIMEZONE" && !used.Contains(component.Find("TZID")?.Value.Trim() ?? "")).ToList().ForEach(_calendar.Remove);
        _calendar.Add(proposal);
    }

    /// <summary>Copies the exceptions of another object of the same series, with the definitions of their zones.</summary>
    public void TakeExceptions(SeriesEditor other)
    {
        if (_item?.AnchorStart is not { } start)
        {
            throw new CalendarEditException(CalendarEditProblem.OccurrenceNotFound);
        }

        foreach (var zone in other._calendar.Components.Where(component => component.Name == "VTIMEZONE").ToList())
        {
            var id = zone.Find("TZID")?.Value.Trim();
            if (!_calendar.Components.Any(component => component.Name == "VTIMEZONE" && component.Find("TZID")?.Value.Trim() == id))
            {
                _calendar.InsertBefore(_calendar.Components.FirstOrDefault(CalendarObject.IsItem), zone.Clone());
            }
        }

        foreach (var exception in other._exceptions)
        {
            if (FindException(OccurrenceKey.Format(OccurrenceKey.Align(exception.Original, start))) is { } known)
            {
                _calendar.Remove(known.Component);
            }

            _calendar.InsertAfter(_calendar.Components.LastOrDefault(CalendarObject.IsItem), exception.Component.Clone());
        }

        Refresh();
    }

    public void TakeFromMessage(bool keepsPeople)
    {
        _calendar.RemoveAll("METHOD");
        foreach (var component in _calendar.Components.Where(CalendarObject.IsItem).ToList())
        {
            component.Components.Where(part => part.Name == "VALARM" && part.Find("ACTION")?.Value.Trim().ToUpperInvariant() is not ("DISPLAY" or "AUDIO"))
                .ToList().ForEach(component.Remove);
            if (!keepsPeople)
            {
                component.RemoveAll("ORGANIZER", "ATTENDEE");
            }
        }

        Refresh();
    }

    /// <summary>Leaves only what somebody else may know, of one occurrence or of everything.</summary>
    public void PassOn(string? key, CopyDetail detail, string busy, string? uid)
    {
        if (key is not null)
        {
            var target = FindException(key) is { } known ? known.Component : CreateException(FindOccurrence(key)).Component;
            _calendar.Components.Where(CalendarObject.IsItem).ToList().ForEach(_calendar.Remove);
            _calendar.Add(target);
            target.RemoveAll([.. RecurrenceProperties, "RECURRENCE-ID"]);
        }

        _calendar.Lines.Where(line => line.Name is not ("VERSION" or "CALSCALE")).ToList().ForEach(_calendar.Remove);
        _calendar.Set(ContentLine.Create("PRODID", CalendarObject.ProductId));
        foreach (var component in _calendar.Components.Where(CalendarObject.IsItem).ToList())
        {
            component.Components.Where(part => part.Name == "VALARM").ToList().ForEach(component.Remove);
            component.Lines.Where(line => PersonalProperties.Contains(line.Name) || (line.Name.StartsWith("X-", StringComparison.Ordinal) && !ItemReader.JoinProperties.Contains(line.Name)
                && line.Name is not "X-ALT-DESC")).ToList().ForEach(component.Remove);
            if (detail != CopyDetail.Everything)
            {
                // What is new or unknown stays away by itself.
                component.Lines.Where(line => !TimeProperties.Contains(line.Name) && line.Name != "SUMMARY").ToList().ForEach(component.Remove);
            }

            if (detail == CopyDetail.Busy)
            {
                component.Set(ContentLine.CreateText("SUMMARY", busy));
            }

            if (uid is not null)
            {
                component.Set(ContentLine.Create("UID", uid));
            }
        }

        Refresh();
    }

    public void ResolveFloatingTimes(DateTimeZone zone)
    {
        foreach (var component in _calendar.Components.Where(CalendarObject.IsItem).ToList())
        {
            var writer = Writer(component);
            foreach (var line in component.Lines.Where(line =>
                line.Name is "DTSTART" or "DTEND" or "DUE" or "RECURRENCE-ID" or "EXDATE" or "RDATE").ToList())
            {
                var times = _zones.ReadTimes(line).ToList();
                if (times.Count != 0 && times.TrueForAll(time => time.Kind == TimeKind.Floating))
                {
                    var zoned = writer.CreateTimeLine(line.Name, EventTime.Zoned(times[0].Nominal, zone));
                    component.Replace(line, line.WithParameter("TZID", zoned.Parameter("TZID")!));
                }
            }

            if (component.Find("RRULE") is { } rule && RecurrenceRule.Parse(rule.Value) is { Until: { Kind: TimeKind.Floating } until }
                && _zones.ReadTime(component.Find("DTSTART")) is { Kind: TimeKind.Zoned } start)
            {
                component.Replace(rule, rule.WithValue(
                    RecurrenceRule.SetPart(rule.Value, "UNTIL", PatternMapper.FormatUntil(start.WithLocal(until.Nominal)))));
            }
        }
    }

    private static ContentComponent CreateCalendar()
    {
        var calendar = new ContentComponent("VCALENDAR");
        calendar.Add(ContentLine.Create("VERSION", "2.0"));
        calendar.Add(ContentLine.Create("PRODID", CalendarObject.ProductId));
        calendar.Add(ContentLine.Create("CALSCALE", "GREGORIAN"));
        return calendar;
    }

    private void ReadItems()
    {
        var uids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var component in _calendar.Components.Where(CalendarObject.IsItem))
        {
            var item = ItemReader.Read(component, _zones) ?? throw new CalendarEditException(CalendarEditProblem.Unreadable);
            uids.Add(item.Uid);
            if (item.RecurrenceId is { } original)
            {
                _exceptions.Add(new(component, item, original));
            }
            else if (_main is null)
            {
                (_main, _item) = (component, item);
            }
            else
            {
                throw new CalendarEditException(CalendarEditProblem.Unreadable);
            }
        }

        if (uids.Count > 1 || (_main is null && _exceptions.Count == 0))
        {
            throw new CalendarEditException(CalendarEditProblem.Unreadable);
        }

        if (_item?.AnchorStart is { } start)
        {
            for (var index = 0; index < _exceptions.Count; index++)
            {
                _exceptions[index] = _exceptions[index] with { Original = OccurrenceKey.Align(_exceptions[index].Original, start) };
            }
        }
    }

    private void Refresh()
    {
        _exceptions.Clear();
        (_main, _item) = (null, null);
        if (_calendar.Components.Any(CalendarObject.IsItem))
        {
            ReadItems();
        }
    }

    private ItemWriter Writer(ContentComponent component) => new(_calendar, component, _zones);

    private RecurrenceRule? ReadRule() => _main?.Find("RRULE") is { } line ? RecurrenceRule.Parse(line.Value) : null;

    private Override? FindException(string key) => _exceptions.Find(exception => OccurrenceKey.Format(exception.Original) == key);

    private EventTime FindOccurrence(string key) =>
        TryFindOccurrence(key) ?? throw new CalendarEditException(CalendarEditProblem.OccurrenceNotFound);

    private EventTime? TryFindOccurrence(string key) =>
        _item is null ? null : new OccurrenceBuilder(_expander).FindOccurrence(_item, key, Limits);

    /// <summary>The occurrence at which a series is divided. It may be one that was changed.</summary>
    private EventTime FindSplitPoint(string key)
    {
        if (_item?.Recurrence is not { } recurrence || _item.AnchorStart is null)
        {
            throw new CalendarEditException(CalendarEditProblem.OccurrenceNotFound);
        }

        if (recurrence.RuleTexts.Count > 1 || _main!.Find("EXRULE") is not null || (recurrence.RuleTexts.Count == 1 && ReadRule() is null))
        {
            throw new CalendarEditException(CalendarEditProblem.RecurrenceUnsupported);
        }

        return FindException(key)?.Original ?? FindOccurrence(key);
    }

    /// <summary>Whether the rule yields anything from the given time on.</summary>
    private bool HasRuleMatches(EventTime from, string ruleText)
    {
        var window = new Interval(from.CoarseInstant, from.CoarseInstant + Duration.FromDays(366 * 100));
        return _expander.Expand(new(_item!.AnchorStart!, [ruleText], []), window, Limits with { MaxOccurrences = 1 }).Starts.Count != 0;
    }

    private bool IsRuleMatch(EventTime time, string ruleText) => _expander.Expand(new(_item!.AnchorStart!, [ruleText], []),
        new(time.CoarseInstant, time.CoarseInstant + Duration.FromSeconds(1)), Limits).Starts.Count != 0;

    private int CountBefore(RecurrenceRule rule, EventTime occurrence) =>
        _expander.CountBefore(_item!.AnchorStart!, rule, occurrence, Limits)
        ?? throw new CalendarEditException(CalendarEditProblem.RecurrenceUnsupported);

    /// <summary>Copies the series as an exception with the times of one occurrence.</summary>
    private (ContentComponent Component, ContentComponent Copy) CreateException(EventTime occurrence)
    {
        var component = _main!.Clone();
        component.RemoveAll(RecurrenceProperties);
        MoveTo(component, occurrence);
        component.InsertBefore(component.Find("DTSTART") ?? component.Find("DUE"), CreateLineLikeStart("RECURRENCE-ID", occurrence));
        return (component, component.Clone());
    }

    /// <summary>Gives a copy of the series the times of one occurrence. The zone of each line stays.</summary>
    private void MoveTo(ContentComponent component, EventTime occurrence)
    {
        if (component.Find("DTSTART") is { } start)
        {
            component.Replace(start, start.WithValue(CalendarValues.FormatTime(occurrence)));
        }

        if ((component.Find("DTEND") ?? component.Find("DUE")) is { } end)
        {
            component.Replace(end, end.WithValue(CalendarValues.FormatTime(OccurrenceBuilder.EndOf(_item!, occurrence))));
        }
    }

    /// <summary>Writes an original start in the value type of the series, with the same zone name.</summary>
    private ContentLine CreateLineLikeStart(string name, EventTime occurrence)
    {
        var start = _main!.Find("DTSTART") ?? _main.Find("DUE")!;
        return ContentLine.Create(name, CalendarValues.FormatTime(occurrence),
            [.. start.Parameters.Where(parameter => parameter.Name is "TZID" or "VALUE")]);
    }

    private bool RemoveRecurrence(ContentComponent main)
    {
        var hadRecurrence = Array.Exists(RecurrenceProperties, name => main.Find(name) is not null);
        main.RemoveAll(RecurrenceProperties);
        KeepExceptions(_ => false);
        return hadRecurrence;
    }

    private bool UpdateRule(
        ContentComponent main, RecurrenceDraft? draft, CalendarItem? oldItem, RecurrenceRule? oldRule, EventTime? newStart,
        bool isMoved, ExceptionHandling exceptions)
    {
        var line = main.Find("RRULE");
        if (newStart is null)
        {
            return draft is null && line is null ? false : throw new CalendarEditException(CalendarEditProblem.InvalidTimes);
        }

        var oldRecurrence = oldItem?.Recurrence;
        var oldStart = oldItem?.AnchorStart;
        var newText = draft is null ? line?.Value : PatternMapper.ToRule(draft, newStart);
        var hasNewPattern = draft is not null && (oldRecurrence?.Pattern is not { } oldPattern
            || PatternMapper.ToRule(new(oldPattern, RecurrenceRange.Never), newStart) != PatternMapper.ToRule(draft with { Range = RecurrenceRange.Never }, newStart));
        var hasNewRange = draft is not null && draft.Range != oldRecurrence?.Range;
        if (draft is not null && !hasNewPattern && !hasNewRange && !isMoved)
        {
            // The rule says the same in other words, for example BYDAY=2TU for BYDAY=TU;BYSETPOS=2.
            newText = line?.Value;
        }
        else if (draft is null && isMoved && newText is not null && oldRule?.Until is not null && oldRule.Frequency >= RecurrenceFrequency.Daily)
        {
            var lastDay = PatternMapper.LastDay(oldRule.Until, oldStart!);
            newText = RecurrenceRule.SetPart(newText, "UNTIL", PatternMapper.FormatUntil(newStart.WithLocal(lastDay.At(new(23, 59, 59)))));
        }

        CheckStart(newText, newStart, oldRule, oldStart, isMoved || hasNewPattern);
        if (newText is not null && newText != line?.Value)
        {
            main.Set(line?.WithValue(newText) ?? ContentLine.Create("RRULE", newText));
        }

        if (hasNewPattern)
        {
            main.RemoveAll("RDATE", "EXRULE");
        }

        if (isMoved || hasNewPattern || hasNewRange)
        {
            AdjustExceptions(main, oldItem, newStart, newText, isMoved || hasNewPattern, hasNewPattern, exceptions);
        }

        return hasNewPattern || hasNewRange;
    }

    /// <summary>
    /// The start has to be an occurrence of the rule. A series of another program that breaks this rule may still be moved
    /// to another time.
    /// </summary>
    private void CheckStart(string? ruleText, EventTime start, RecurrenceRule? oldRule, EventTime? oldStart, bool isChanged)
    {
        if (!isChanged || ruleText is null || RecurrenceRule.Parse(ruleText) is not { } rule)
        {
            return;
        }

        var wasUnusual = oldRule is not null && oldStart is not null && !_expander.StartsWithMatch(oldStart, oldRule, Limits);
        if (!wasUnusual && !_expander.StartsWithMatch(start, rule, Limits))
        {
            throw new CalendarEditException(CalendarEditProblem.StartOutsidePattern);
        }
    }

    private void AdjustExceptions(
        ContentComponent main, CalendarItem? oldItem, EventTime newStart, string? ruleText, bool areAllAffected,
        bool hasNewPattern, ExceptionHandling handling)
    {
        if (oldItem?.AnchorStart is not { } oldStart)
        {
            return;
        }

        // A new end affects only what lies behind it.
        var extraDates = main.FindAll("RDATE").SelectMany(_zones.ReadTimes).ToList();
        var series = new RecurrenceInput(newStart, ruleText is null ? [] : [ruleText], extraDates);
        bool IsAffected(EventTime original) => areAllAffected || _expander.Expand(series,
            new(original.CoarseInstant, original.CoarseInstant + Duration.FromSeconds(1)), Limits).Starts.Count == 0;
        var excluded = (oldItem.Recurrence?.ExcludedDates ?? []).Select(time => OccurrenceKey.Align(time, oldStart)).ToList();
        var affected = excluded.Count(IsAffected) + _exceptions.Count(exception => IsAffected(exception.Original));
        if (affected == 0 && !(areAllAffected && extraDates.Count != 0))
        {
            return;
        }

        var canShift = !hasNewPattern && areAllAffected && oldStart.Kind == newStart.Kind && oldStart.Kind != TimeKind.Date
            && oldStart.Date == newStart.Date && Equals(oldStart.Zone, newStart.Zone);
        switch (handling)
        {
            case ExceptionHandling.Fail when affected != 0:
                throw new CalendarEditException(CalendarEditProblem.ExceptionsAffected, affected);
            case ExceptionHandling.Shift when affected != 0 && !canShift:
                throw new CalendarEditException(CalendarEditProblem.ShiftNotPossible, affected);
            case ExceptionHandling.Drop:
                KeepDates(main, time => !IsAffected(OccurrenceKey.Align(time, oldStart)), "EXDATE");
                KeepExceptions(original => !IsAffected(original));
                break;
            default:
                break;
        }

        if (canShift)
        {
            Shift(main, oldStart, Period.Between(oldStart.Nominal, newStart.Nominal, PeriodUnits.Seconds));
        }
    }

    /// <summary>Moves everything that belongs to an occurrence by the difference of the times of day.</summary>
    private void Shift(ContentComponent main, EventTime oldStart, Period offset)
    {
        EventTime Move(EventTime time) => time.WithLocal(time.Nominal + offset);
        foreach (var line in main.Lines.Where(line => line.Name is "EXDATE" or "RDATE").ToList())
        {
            var moved = _zones.ReadTimes(line).Select(time => Move(OccurrenceKey.Align(time, oldStart))).ToList();
            if (moved.Count == 0)
            {
                continue;
            }

            main.Replace(line, CreateLineLikeStart(line.Name, moved[0]).WithValue(string.Join(',', moved.Select(CalendarValues.FormatTime))));
        }

        foreach (var exception in _exceptions)
        {
            var writer = Writer(exception.Component);
            exception.Component.Set(CreateLineLikeStart("RECURRENCE-ID", Move(exception.Original)));
            writer.Apply(new()
            {
                Start = new(exception.Item.AnchorStart is { } start ? Move(start) : null),
                End = new(exception.Item.AnchorEnd is { } end ? Move(end) : null)
            }, exception.Item, _context);
            Stamp(exception.Component, isRelevant: true);
        }
    }

    /// <summary>Removes single dates from EXDATE and RDATE. A line that keeps all its dates is not touched.</summary>
    private void KeepDates(ContentComponent component, Func<EventTime, bool> isKept, params ReadOnlySpan<string> names)
    {
        foreach (var name in names.Length == 0 ? ["EXDATE", "RDATE"] : names)
        {
            foreach (var line in component.FindAll(name).ToList())
            {
                var values = line.Value.Split(',');
                var kept = values.Where(value =>
                    _zones.ReadTimes(line.WithValue(value)).All(time => isKept(OccurrenceKey.Align(time, _item!.AnchorStart!)))).ToList();
                if (kept.Count == 0)
                {
                    component.Remove(line);
                }
                else if (kept.Count < values.Length)
                {
                    component.Replace(line, line.WithValue(string.Join(',', kept)));
                }
            }
        }
    }

    private void KeepExceptions(Func<EventTime, bool> isKept)
    {
        foreach (var exception in _exceptions.Where(exception => !isKept(exception.Original)).ToList())
        {
            _calendar.Remove(exception.Component);
            _exceptions.Remove(exception);
        }
    }

    /// <summary>Whether the object still has something to show. A series without an end always has.</summary>
    private bool HasOccurrences()
    {
        if (_exceptions.Count != 0)
        {
            return true;
        }

        if (_item is not { Recurrence: { } recurrence, AnchorStart: { } start })
        {
            return _item is not null;
        }

        var window = new Interval(start.CoarseInstant, start.CoarseInstant + Duration.FromDays(366 * 100));
        var excluded = recurrence.ExcludedDates.Select(time => OccurrenceKey.Align(time, start).CoarseInstant).ToHashSet();
        return _expander.Expand(new(start, recurrence.RuleTexts, recurrence.ExtraDates), window,
            Limits with { MaxOccurrences = excluded.Count + 1 }).Starts.Any(time => !excluded.Contains(time.CoarseInstant));
    }

    /// <summary>
    /// Records the change. The sequence number rises only if the user organises the meeting and the attendees have to know.
    /// </summary>
    private void Stamp(ContentComponent component, bool isRelevant)
    {
        var now = CalendarValues.FormatInstant(_context.Now);
        component.Set(ContentLine.Create("DTSTAMP", now));
        component.Set(ContentLine.Create("LAST-MODIFIED", now));
        if (isRelevant && component.Find("ORGANIZER") is { } organizer
            && _context.UserAddresses.Contains(ItemReader.ReadAddress(organizer.Value), StringComparer.OrdinalIgnoreCase))
        {
            var sequence = component.Find("SEQUENCE")?.Value;
            var isNumber = int.TryParse(sequence, NumberStyles.None, CultureInfo.InvariantCulture, out var number);
            component.Set(ContentLine.Create("SEQUENCE", Format(isNumber && number < int.MaxValue ? number + 1 : 1)));
        }
    }

    /// <summary>A new series is a new invitation, so nobody has answered it.</summary>
    private static void ResetResponses(ContentComponent component)
    {
        foreach (var line in component.FindAll("ATTENDEE").ToList())
        {
            component.Replace(line, line.WithParameter("PARTSTAT", "NEEDS-ACTION").WithParameter("RSVP", "TRUE"));
        }
    }

    private static EventTime Before(EventTime occurrence) => occurrence.Kind == TimeKind.Date
        ? EventTime.AllDay(occurrence.Date.PlusDays(-1))
        : occurrence.WithInstant(occurrence.CoarseInstant - Duration.FromSeconds(1));

    private static bool HaveSameText(ContentComponent left, ContentComponent right) =>
        ContentDocument.Create(left.Clone()).Write() == ContentDocument.Create(right.Clone()).Write();

    private static string Format(int number) => number.ToString(CultureInfo.InvariantCulture);

    private sealed record Override(ContentComponent Component, CalendarItem Item, EventTime Original);
}
