using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Server.Services.Notices;
using Xunit;

namespace Cowlook.Tests;

public sealed class PushTests
{
    [Fact]
    public void The_example_of_the_standard_comes_out_as_it_is_printed_there()
    {
        // RFC 8291, section 5 and appendix A.
        const string ownPublic = "BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8";
        var point = Decode(ownPublic);
        using var pair = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256, D = Decode("yfWPiYE-n46HLnH0KqZOF1fJJU3MYrct3AELtAQ-oRw"), Q = new() { X = point[1..33], Y = point[33..] }
        });
        var sent = PushCipher.Encrypt("When I grow up, I want to be a watermelon"u8, Decode("BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4"),
            Decode("BTBZMqHH6r4Tts7J_aSIgg"), pair, Decode("DGv6ra1nlYgDCS1FRnbzlw"));
        Assert.Equal("DGv6ra1nlYgDCS1FRnbzlwAAEABBBP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A_yl95bQpu6cVPTpK4Mqgkf1CXztLVBSt2Ks3oZwbuwXPXLWyouBWLVWGNWQexSgSxsj_Qulcy4a-fN",
            Base64Url.EncodeToString(sent));
    }

    [Fact]
    public void Only_a_point_on_the_curve_is_a_key()
    {
        using var pair = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var key = PushCipher.ToPoint(pair.ExportParameters(false));
        Assert.True(PushCipher.IsKey(key));
        Assert.False(PushCipher.IsKey(key[..64]));
        Assert.False(PushCipher.IsKey([4, .. new byte[64]]));
        Assert.False(PushCipher.IsKey([.. key.Take(64), (byte)(key[64] ^ 1)]));
    }

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/abc", true)]
    [InlineData("https://web.push.apple.com/abc", true)]
    [InlineData("https://wns2-am3p.notify.windows.com/w/?token=abc", true)]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://fcm.googleapis.com:8443/abc", false)]
    [InlineData("https://someone@fcm.googleapis.com/abc", false)]
    [InlineData("https://fcm.googleapis.com.example.org/abc", false)]
    [InlineData("https://push.apple.com.example.org/abc", false)]
    [InlineData("https://notpush.apple.com/abc", false)]
    [InlineData("https://localhost/abc", false)]
    [InlineData("nonsense", false)]
    public void Only_push_services_of_browsers_are_spoken_to(string endpoint, bool isKnown) => Assert.Equal(isKnown, PushClient.IsKnown(endpoint));

    [Theory]
    [InlineData("en", "auto", false, "Thu, 31 Dec, 14:05 · Room 1")]
    [InlineData("en", "12h", false, "Thu, 31 Dec, 2:05 PM · Room 1")]
    [InlineData("de", "auto", false, "Do, 31. Dez, 14:05 · Room 1")]
    [InlineData("de", "auto", true, "Do, 31. Dez · Room 1")]
    public void A_reminder_says_when_and_where(string language, string timeFormat, bool isAllDay, string expected) =>
        Assert.Equal(expected, new NoticeText(language, timeFormat).Describe(new("1", "event", Guid.Empty, null, Guid.Empty, Guid.Empty, "Title", "Room 1", null, "2026-12-31T14:05:00", isAllDay, null, default, "due"))
            .Replace("Dez.", "Dez", StringComparison.Ordinal));

    private static byte[] Decode(string text) => Base64Url.DecodeFromChars(text);
}
