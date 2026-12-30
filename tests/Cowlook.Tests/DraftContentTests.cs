using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class DraftContentTests
{
    /// <summary>A part that is forgotten here is lost when a draft is saved with a change, and for the encryption nobody would notice.</summary>
    [Fact]
    public void Nothing_a_person_can_change_is_lost()
    {
        MailAddress[] people = [new("Ann", "ann@example.org")];
        var draft = new Draft(Guid.CreateVersion7(), Guid.CreateVersion7(), "\"2\"", "new", null, new("Me", "me@example.org"), people, [.. people], [.. people], "Subject", "<p>Text</p>", "high", [],
            DateTimeOffset.UnixEpoch, IsPlainText: true, RequestsReceipt: true, Signs: true, Encrypts: true, ReplyTo: [.. people]);
        var content = draft.ToContent();
        Assert.All(typeof(DraftContent).GetProperties(), property =>
        {
            var value = property.GetValue(content);
            Assert.Equal(typeof(Draft).GetProperty(property.Name)!.GetValue(draft), value);
            Assert.False(value is false or null or "normal", $"The test needs a value for {property.Name} that differs from the default.");
        });
    }
}
