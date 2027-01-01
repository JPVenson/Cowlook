using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Which signature a message begins with: the one of the sender, of the account, or none.</summary>
public sealed class SignatureChoiceTests
{
    private static readonly Guid Account = Guid.CreateVersion7(), Other = Guid.CreateVersion7();
    private static readonly Signature Work = new(Guid.CreateVersion7(), Account, "Work", "<p>Work</p>"), Brief = new(Guid.CreateVersion7(), Account, "Brief", "<p>Brief</p>"),
        Plan = new(Guid.CreateVersion7(), Account, "Plan", "<p>Plan</p>", IsTemplate: true);

    private static readonly IReadOnlyList<AccountSignatures> Defaults = [new(Other, Brief.Id, Brief.Id), new(Account, Work.Id, Brief.Id)];

    [Fact]
    public void Nobody_gets_a_signature_they_have_not_chosen()
    {
        var sender = Sender("me@example.org");
        Assert.Null(Choose(sender, null));
        Assert.Null(Choose(sender, []));
        Assert.Null(Choose(sender, [new(Other, Work.Id, Work.Id)]));
        Assert.Null(Choose(sender, [new(Account)]));
    }

    [Fact]
    public void The_account_decides_where_the_sender_does_not()
    {
        Assert.Equal((Work, Brief), (Choose(Sender("me@example.org"), Defaults), Choose(Sender("me@example.org"), Defaults, isReply: true)));
        Assert.Equal((Brief, Brief), (Choose(Sender("me@example.org", Brief.Id), Defaults), Choose(Sender("me@example.org", Brief.Id), Defaults, isReply: true)));
        Assert.Equal((Work, null), (Choose(Sender("me@example.org", null, Signature.None), Defaults), Choose(Sender("me@example.org", null, Signature.None), Defaults, isReply: true)));
    }

    /// <summary>It was so before accounts had signatures, and stays for everybody who gives the account none.</summary>
    [Fact]
    public void An_unknown_address_takes_the_signature_of_the_account_and_otherwise_that_of_the_usual_sender()
    {
        var usual = Sender("me@example.org", Brief.Id) with { IsDefault = true };
        Assert.Equal(Brief, Choose(null, null, others: usual));
        Assert.Equal(Work, Choose(null, Defaults, others: usual));
        Assert.Equal(Work, Choose(null, Defaults, others: usual with { SignatureForNew = Signature.None }));
        Assert.Null(Choose(null, null, others: usual with { SignatureForNew = Signature.None }));
        Assert.Null(Choose(Sender("other@example.org"), null, others: usual));
    }

    [Fact]
    public void A_signature_that_is_gone_and_a_template_are_none()
    {
        Assert.Null(Choose(Sender("me@example.org"), [new(Account, Guid.CreateVersion7())]));
        Assert.Null(Choose(Sender("me@example.org"), [new(Account, Plan.Id)]));
        Assert.Equal(Work, Choose(Sender("me@example.org", Guid.CreateVersion7()), Defaults));
    }

    private static Identity Sender(string address, Guid? forNew = null, Guid? forReply = null) => new(Guid.CreateVersion7(), Account, address, null, null, "user", IsDefault: false, forNew, forReply);

    private static Signature? Choose(Identity? sender, IReadOnlyList<AccountSignatures>? defaults, bool isReply = false, params Identity[] others) =>
        new SenderOptions([.. others], [Brief, Plan, Work], [], CanType: true, []).ChooseSignature(Account, sender, isReply, defaults);
}
