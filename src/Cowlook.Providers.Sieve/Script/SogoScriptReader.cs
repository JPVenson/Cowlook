using System.Globalization;
using System.Text;
using Cowlook.Core.Sogo;

namespace Cowlook.Providers.Sieve.Script;

/// <summary>
/// Finds the filters again in the script SOGo makes of them (its class SOGoSieveManager). Names and filters that are switched off are not in
/// it. Nothing is guessed: what does not have the form SOGo gives it comes as a filter with its text.
/// </summary>
internal sealed class SogoScriptReader : ISogoScriptReader
{
    private static readonly string[] Headers = ["to", "cc", "from", "subject"];
    private static readonly string[] Actions = ["fileinto", "addflag", "redirect", "keep", "discard", "stop", "reject"];

    /// <summary>SOGo makes none of these from a filter. They belong to its notices about new mail.</summary>
    private static readonly string[] NoticeCommands = ["set", "notify"];

    public SogoSettings? Read(ReadOnlyMemory<byte> script)
    {
        var text = Encoding.UTF8.GetString(script.Span);
        try
        {
            return Read(SieveParser.Parse(text), text);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static SogoSettings Read(IReadOnlyList<SieveNode> commands, string text)
    {
        var filters = new List<SogoFilter>();
        SogoReply? reply = null;
        SogoForwarding? forwarding = null;
        var notices = new List<SieveNode>();
        commands = [.. commands.Where(command => command.Name != "require")];
        for (var index = 0; index < commands.Count;)
        {
            var command = commands[index];
            if (Actions.Contains(command.Name))
            {
                // Actions outside of a condition are of a filter for every message, or the forwarding. Only their place tells which.
                var run = commands.Skip(index).TakeWhile(other => Actions.Contains(other.Name)).ToArray();
                var before = forwarding is null && index == 0 ? CountFirst(run) : 0;
                var after = forwarding is null && commands.Skip(index + run.Length).All(IsNotice) ? CountLast(run) : 0;

                // With nothing else in the script both can be meant, and then it is the one that leaves nothing over.
                (before, after) = after != 0 && before != run.Length ? (0, after) : (before, 0);

                forwarding ??= before != 0 ? ReadForwarding(run[..before], isFirst: true) : after != 0 ? ReadForwarding(run[^after..], isFirst: false) : null;
                filters.AddRange(ReadRun(run[before..^after], text));
                index += run.Length;
                continue;
            }

            index++;
            if (IsNotice(command))
            {
                notices.Add(command);
            }
            else if (reply is null && command is { Name: "if", Tests: [var test], Block: [.., _] block } && Array.Find([.. block], action => action.Name == "vacation") is { } guarded)
            {
                reply = ReadReply(guarded, [.. Flatten(test)], block.Any(action => action.Name == "discard"));
            }
            else if (reply is null && command.Name == "vacation")
            {
                reply = ReadReply(command, [], discards: false);
            }
            else
            {
                filters.Add(ReadFilter(command, isFollowed: index < commands.Count && commands[index].Name is "elsif" or "else") ?? Unknown(text, command, command));
            }
        }

        // The reply sets a variable as well, if its subject names that of the message.
        if (notices.Find(command => command.Name == "notify") is { } notice)
        {
            filters.Add(new(Name: null, IsActive: true, IsAny: false, [], [new("notify", notice.Texts is [.., [var target]] ? target.Split('?')[0] : null)]));
        }

        return new() { Filters = filters, Reply = reply, Forwarding = forwarding };
    }

    private static SogoFilter Unknown(string text, SieveNode first, SieveNode last) => new(Name: null, IsActive: true, IsAny: false, [], [], text[first.Start..last.End]);

    /// <summary>"keep" and then the addresses, which SOGo puts before everything else if somebody wants all mail to be sent on.</summary>
    private static int CountFirst(SieveNode[] run)
    {
        var start = run[0].Name == "keep" ? 1 : 0;
        var targets = run.Skip(start).TakeWhile(action => action.Name == "redirect").Count();
        return targets == 0 ? 0 : start + targets;
    }

    /// <summary>The addresses and then "keep", at the end of everything.</summary>
    private static int CountLast(SieveNode[] run)
    {
        var end = run[^1].Name == "keep" ? 1 : 0;
        var targets = run.Reverse().Skip(end).TakeWhile(action => action.Name == "redirect").Count();
        return targets == 0 ? 0 : targets + end;
    }

    private static SogoForwarding ReadForwarding(SieveNode[] run, bool isFirst) =>
        new([.. run.Where(action => action.Name == "redirect").Select(action => action.Texts is [[var address]] ? address : "")], run.Any(action => action.Name == "keep"), isFirst);

    private static IEnumerable<SogoFilter> ReadRun(SieveNode[] run, string text)
    {
        // A filter ends with its "stop". Two others that follow each other do the same as one that does both.
        var start = 0;
        for (var index = 0; index < run.Length; index++)
        {
            if (run[index].Name == "stop" || index == run.Length - 1)
            {
                yield return ReadActions(run[start..(index + 1)]) is { } actions ? new(Name: null, IsActive: true, IsAny: false, [], actions) : Unknown(text, run[start], run[index]);
                start = index + 1;
            }
        }
    }

    private static SogoFilter? ReadFilter(SieveNode command, bool isFollowed)
    {
        if (isFollowed || command is not { Name: "if", Tests: [var test], Block: [_, ..] block } || ReadActions(block) is not { } actions)
        {
            return null;
        }

        var tests = (test.Name is "allof" or "anyof" ? test.Tests : [test]).Select(ReadTest).ToArray();
        return tests.Length == 0 || tests.Contains(null) ? null : new(Name: null, IsActive: true, test.Name == "anyof", [.. tests.OfType<SogoFilterTest>()], actions);
    }

    private static SogoFilterTest? ReadTest(SieveNode test)
    {
        var suffix = "";
        if (test is { Name: "not", Tests: [var inner] })
        {
            (test, suffix) = (inner, "_not");
        }

        if (test.Name == "size" && test.Arguments is [{ Tag: { } bound }, { Number: { } size }] && bound is ":over" or ":under")
        {
            return size % 1024 == 0 ? new("size", bound[1..] + suffix, $"{size / 1024}") : null;
        }

        string[] operations = [":is", ":contains", ":matches", ":regex"];
        if (operations.SingleOrDefault(test.Has) is not { } operation || HasOtherTags(test, operation))
        {
            return null;
        }

        return (test.Name, test.Texts) switch
        {
            // The comparator of a regular expression stands before the header.
            ("header", [["i;octet"], [var header], [var value]]) when operation == ":regex" => ForHeader(header, value),
            ("header", [[var header], [var value]]) => ForHeader(header, value),
            ("address", [["to", "cc"], [var value]]) => new("to_or_cc", operation[1..] + suffix, value),
            ("address", [[var header], [var value]]) when Headers.Contains(header.ToLowerInvariant()) => new(header.ToLowerInvariant(), operation[1..] + suffix, value),
            ("body", [[var value]]) when test.Has(":text") => new("body", operation[1..] + suffix, value),
            ("body", [["i;octet"], [var value]]) when operation == ":regex" => new("body", operation[1..] + suffix, value),
            _ => null
        };

        SogoFilterTest ForHeader(string header, string value) => header == "subject" ? new("subject", operation[1..] + suffix, value) : new("header", operation[1..] + suffix, value, header);
    }

    /// <summary>Another tag changes what a test means, for example to the domain of an address.</summary>
    private static bool HasOtherTags(SieveNode test, string operation) => test.Arguments.Any(argument => argument.Tag is { } tag && tag != operation
        && !(tag == ":text" && test.Name == "body") && !(tag == ":comparator" && operation == ":regex") && !(tag == ":all" && test.Name == "address"));

    private static List<SogoFilterAction>? ReadActions(IReadOnlyList<SieveNode> commands)
    {
        var actions = new List<SogoFilterAction>();
        foreach (var command in commands)
        {
            SogoFilterAction? action = (command.Name, command.Texts) switch
            {
                ("keep" or "discard" or "stop", []) when command.Arguments.Count == 0 => new(command.Name),
                ("fileinto", [[var folder]]) when command.Arguments.All(argument => argument.Tag is null or ":create") => new("fileinto", folder),
                ("redirect" or "reject", [[var argument]]) when command.Arguments.Count == 1 => new(command.Name, argument),
                ("notify", [[var target]]) when command.Arguments.Count == 1 => new("notify", target),
                ("addflag", [[var flag]]) when command.Arguments.Count == 1 => new("addflag", flag switch { "\\Seen" => "seen", "\\Flagged" => "flagged", _ => flag }),
                _ => null
            };
            if (action is null || command.Tests.Count != 0 || command.Block is not null)
            {
                return null;
            }

            actions.Add(action);
        }

        return actions;
    }

    private static SogoReply ReadReply(SieveNode vacation, SieveNode[] tests, bool discards) => new(
        IsOn: true, vacation.Arguments is [.., { Texts: [var text] }] ? text : "", vacation.After(":subject")?.Texts is [var subject] ? subject : null, (int)Math.Min(vacation.After(":days")?.Number ?? 7, 365),
        FindDay(tests, "ge"), FindDay(tests, "le"),
        tests.Any(test => test.Name == "date" || (test.Name == "currentdate" && test.Texts is [.., ["weekday"], _])), discards);

    /// <summary>A test for the day: <c>currentdate :value "ge" "date" "2026-12-31"</c>.</summary>
    private static DateOnly? FindDay(SieveNode[] tests, string relation) => tests.Where(test => test.Name == "currentdate" && test.After(":value")?.Texts is [var found] && found == relation)
        .Select(test => test.Texts is [_, ["date"], [var day]] && DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : (DateOnly?)null).FirstOrDefault(date => date is not null);

    private static IEnumerable<SieveNode> Flatten(SieveNode test) => test.Tests.SelectMany(Flatten).Prepend(test);

    private static bool IsNotice(SieveNode command) => NoticeCommands.Contains(command.Name) || (command is { Name: "if", Block: [_, ..] block } && block.All(action => action.Name == "set"));
}
