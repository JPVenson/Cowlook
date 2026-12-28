using Cowlook.Client.Core.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class ComposeRulesTests
{
    private static readonly SenderOptions Options = new(
        [
            new(null, Guid.Empty, "anna@example.com", "Anna Schmidt", null, "system", IsDefault: true, null, null),
            new(Guid.NewGuid(), Guid.Empty, "sales-2025@example.com", "Old sales", null, "remembered", IsDefault: false, null, null),
            new(Guid.NewGuid(), Guid.Empty, "support@shop.example.com", "Support", null, "user", IsDefault: false, null, null)
        ],
        [], ["example.com", "shop.example.com"], CanType: true);

    [Theory]
    [InlineData("a@b.org", "a@b.org")]
    [InlineData("a@b.org b@c.org", "a@b.org|b@c.org")]
    [InlineData("a@x.org; \"Miller, Bob\" <bob@y.org>, carol@z.org", "a@x.org|Miller, Bob <bob@y.org>|carol@z.org")]
    [InlineData("Last, First <a@b.org>", "Last, First <a@b.org>")]
    [InlineData("a@b.org (Anna)", "Anna <a@b.org>")]
    [InlineData("mailto:a@b.org?subject=x", "a@b.org")]
    [InlineData("foo; a@x.org", "!foo|a@x.org")]
    [InlineData("foo", "!foo")]
    [InlineData("a@b.org\nc@d.org\te@f.org", "a@b.org|c@d.org|e@f.org")]
    [InlineData("<a@b.org>", "a@b.org")]
    [InlineData("a@localhost", "!a@localhost")]
    [InlineData("jörg@example.org", "!jörg@example.org")]
    [InlineData("me@müller.example", "me@müller.example")]
    [InlineData("  ", "")]
    public void Typed_and_pasted_addresses_are_understood_and_nothing_disappears(string text, string expected) =>
        Assert.Equal(expected, string.Join('|', RecipientParser.Parse(text).Select(person =>
            !RecipientParser.IsAddress(person.Address) ? $"!{person.Address}" : person.Name is null ? person.Address : $"{person.Name} <{person.Address}>")));

    [Theory]
    [InlineData("sales", "sales@example.com")]
    [InlineData("support", "support@shop.example.com")]
    [InlineData("sales@sh", "sales@shop.example.com")]
    [InlineData("press@other.org", "press@other.org")]
    [InlineData("Anna S", "anna@example.com")]
    [InlineData("", "anna@example.com")]
    public void Enter_in_the_sender_field_takes_what_the_person_means(string typed, string expected) =>
        Assert.Equal(expected, SenderSuggestions.Create(typed, Options)[0].Address);

    [Fact]
    public void Similar_senders_are_offered_but_not_taken_and_a_typed_one_gets_the_usual_name()
    {
        var found = SenderSuggestions.Create("sales", Options);
        Assert.Equal(["sales@example.com", "sales@shop.example.com", "sales-2025@example.com"], found.Select(sender => sender.Address));
        Assert.Equal("Anna Schmidt", found[0].Name);
    }
}
