using System.Text;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Script;

namespace Cowlook.Providers.Sieve.Tests;

/// <summary>Valid models with everything a model can contain. The same seed gives the same models.</summary>
internal sealed class RandomModels(int seed)
{
    // Pieces that mean something to Sieve, JSON, comments or the protocol are far more likely than chance would make them.
    private static readonly string[] Pieces =
    [
        "\"", "\\", "\\\"", "\"; stop; \"", "\";\"", "\"]", "[", "]", "{", "}", "${", "${cl_d}", "${cl_me_to}", "${1}", "$${", "${${cl_d}{", "$", "#", "/*", "*/", ";",
        "text:", ".", "..", "*", "?", "%", "&", "<", ">", "'", "+", "=?utf-8?Q?x?=", "\\u0022", "\\n", "# cowlook:end", "# cowlook:rule {}", "{3+}", "ä", "ß", "Ω",
        "日本", "😀", "\u00a0", "\u200b", "\u202e", "é", "\ufffd", "\ufeff", "a", "B", "7", " ", "Rechnung", "keep;", "discard;"
    ];

    private readonly Random _random = new(seed);

    public ScriptModel Next()
    {
        var own = new OwnAddresses(
            [.. Many(1, 4, Address).Distinct(StringComparer.OrdinalIgnoreCase)],
            [.. Many(0, 2, Domain).Distinct()],
            Chance(2) ? "+" : null);
        return new ScriptModel
        {
            Guard = Chance(5) ? null : new SpamGuard("X-Spam-Flag", "YES"),
            Own = own,
            Folders = new ScriptFolders(Text(), Text()),
            Reply = new ScriptReply(Reply(), _random.Next(100), new ReplySender(Address(), Chance(4) ? null : Text())),
            Forwarding = new MailForwarding(Chance(2), Many(1, 4, Address), Chance(2)),
            Rules = Many(0, 6, Rule),
            Previous = Chance(2) ? null : new ScriptPrevious(Text().Replace("$", "", StringComparison.Ordinal).Replace("/", "", StringComparison.Ordinal) + "s", Chance(2))
        };
    }

    public string Text()
    {
        var text = new StringBuilder();
        do
        {
            text.Append(Pieces[_random.Next(Pieces.Length)]);
        }
        while (!Chance(4));
        return text.ToString();
    }

    private string Paragraphs() => string.Join('\n', Many(1, 4, () => Chance(5) ? "" : Chance(5) ? "." : Chance(5) ? "\t." + Text() : Text())) + "x";

    private MailRule Rule() => new()
    {
        Id = new RuleId(Id()),
        Name = Text(),
        Enabled = !Chance(4),
        Match = Chance(2) ? RuleMatch.All : RuleMatch.Any,
        Conditions = Many(1, 4, Condition),
        Exceptions = Many(0, 3, Condition),
        Actions = Many(1, 4, Action),
        StopProcessing = Chance(2)
    };

    private RuleCondition Condition() => _random.Next(12) switch
    {
        0 => new FromCondition(Many(1, 3, Address)),
        1 => new ToCondition(Many(1, 3, Address)),
        2 => new SubjectCondition(Many(1, 3, Text)),
        3 => new SenderAddressCondition(Many(1, 3, Text)),
        4 => new RecipientAddressCondition(Many(1, 3, Text)),
        5 => new HasAttachmentCondition(),
        6 => _random.Next(3) switch
        {
            0 => new SizeCondition(MinBytes: _random.NextInt64(1, FilterLimits.MaxSizeBytes)),
            1 => new SizeCondition(MaxBytes: _random.NextInt64(1, FilterLimits.MaxSizeBytes)),
            _ => new SizeCondition(1, _random.NextInt64(1, FilterLimits.MaxSizeBytes))
        },
        7 => new AllMessagesCondition(),
        8 => new RecipientIsMeCondition((RecipientScope)_random.Next(5)),
        9 => new SubjectOrBodyCondition(Many(1, 3, Text)),
        10 => new BodyCondition(Many(1, 3, Text)),
        _ => new HeaderCondition(Chance(2) ? "List-Id" : "X-${cl_d}{\"\\", Many(1, 3, Text))
    };

    private RuleAction Action() => _random.Next(8) switch
    {
        0 => new MarkAsReadAction(),
        1 => new FlagAction(),
        2 => new CopyToFolderAction(new FolderId(Id()), Text()),
        3 => new RedirectToAction(Many(1, 3, Address)),
        4 => new MoveToFolderAction(new FolderId(Id()), Text()),
        5 => new DeleteAction(),
        6 => new CategorizeAction(Chance(2) ? $"$label{_random.Next(1, 6)}" : $"travel-{_random.Next(100)}_x"),
        _ => new MarkAsJunkAction()
    };

    private AutomaticReply Reply()
    {
        var reply = PlainReply();
        return Chance(2) ? reply : reply with { Html = Paragraphs(), ExternalHtml = reply.ExternalText is null ? null : Paragraphs() };
    }

    private AutomaticReply PlainReply() => new()
    {
        Mode = (AutomaticReplyMode)_random.Next(3),
        Start = Chance(3) ? null : Time(),
        End = Chance(3) ? null : Time(),
        Subject = Chance(2) ? null : Text(),
        Text = Paragraphs(),
        ExternalAudience = Chance(3) ? ReplyAudience.None : ReplyAudience.All,
        ExternalText = Chance(2) ? null : Paragraphs(),
        ReplyIntervalDays = _random.Next(1, 31)
    };

    private string Address() => new[] { "anna", "a.b", "o'neil", "x+tag", "50%*off?", "{a}", "$x" }[_random.Next(7)] + _random.Next(1000) + "@" + Domain();

    private string Domain() => new[] { "example.org", "xn--bcher-kva.example", "mail.example.test" }[_random.Next(3)];

    private DateTimeOffset Time() => DateTimeOffset.FromUnixTimeSeconds(_random.NextInt64(1_700_000_000, 1_900_000_000));

    private Guid Id()
    {
        var bytes = new byte[16];
        _random.NextBytes(bytes);
        return new Guid(bytes);
    }

    private List<T> Many<T>(int minimum, int maximum, Func<T> create) => [.. Enumerable.Range(0, _random.Next(minimum, maximum + 1)).Select(_ => create())];

    private bool Chance(int oneIn) => _random.Next(oneIn) == 0;
}
