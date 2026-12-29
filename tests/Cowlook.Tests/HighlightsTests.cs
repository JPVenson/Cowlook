using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Colours for messages in the list.</summary>
public sealed class HighlightsTests
{
    private const string Me = "alice@example.test";

    private static readonly MessageSummary Message = new(Guid.NewGuid(), Guid.Empty, Guid.Empty, Guid.Empty, "mail", "Invoice for June", new("Ben Carter", "ben@Example.org"), [new(null, Me)], 1,
        default, null, 0, null, false, false, false, false, false, false, "high", false, false, []);

    [Fact]
    public void Everything_that_is_given_has_to_hold()
    {
        Assert.Equal("red", Find(Message, Create("red", from: "carter")));
        Assert.Equal("red", Find(Message, Create("red", from: "@example.org", subject: "INVOICE")));
        Assert.Null(Find(Message, Create("red", from: "carter", subject: "Reminder")));
        Assert.Null(Find(Message with { From = null, Subject = null }, Create("red", from: "carter"), Create("red", subject: "Invoice")));
        Assert.Equal("blue", Find(Message, Create("blue", isImportant: true)));
        Assert.Null(Find(Message with { Importance = "normal" }, Create("blue", isImportant: true)));
        Assert.Equal("teal", Find(Message, Create("teal", isOnlyToMe: true)));
        Assert.Null(Find(Message with { ToCount = 4 }, Create("teal", isOnlyToMe: true)));
        Assert.Null(Find(Message with { To = [new(null, "team@example.test")] }, Create("teal", isOnlyToMe: true)));
    }

    [Fact]
    public void The_first_one_that_fits_counts() =>
        Assert.Equal("green", Find(Message, Create("red", from: "ann"), Create("green", subject: "june"), Create("blue", from: "ben")));

    [Fact]
    public void Without_a_condition_or_a_known_colour_it_cannot_be_stored()
    {
        Assert.False(Create("red").IsComplete);
        Assert.False(Create("mauve", from: "ben").IsComplete);
        Assert.False(Create("red", from: " ").IsComplete);
        Assert.False(Create("red", from: "ben", subject: new string('a', 101)).IsComplete);
        Assert.True(Create("red", isOnlyToMe: true).IsComplete);
    }

    private static string? Find(MessageSummary message, params MessageHighlight[] highlights) => Highlights.ColorOf(highlights, message, Me);

    private static MessageHighlight Create(string color, string? from = null, string? subject = null, bool isOnlyToMe = false, bool isImportant = false) => new(Guid.CreateVersion7(), color, from, subject, isOnlyToMe, isImportant);
}
