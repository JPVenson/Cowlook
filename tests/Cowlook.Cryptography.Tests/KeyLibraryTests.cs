using System.Text;
using Cowlook.Core.Cryptography;
using Xunit;

namespace Cowlook.Cryptography.Tests;

public sealed class KeyLibraryTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private readonly TestAuthority _authority = new();
    private readonly KeyLibrary _library;

    public KeyLibraryTests() => _library = new(new(_authority), TimeProvider.System);

    [Fact]
    public void A_new_key_signs_and_encrypts_for_its_address()
    {
        var pair = _library.Create("Ann Größe", "Ann@Example.org", Now, Now.AddYears(2));
        var key = pair.Description;
        Assert.Equal((KeyKinds.OpenPgp, "Ann Größe", "Ed25519", true, true), (key.Kind, key.Name, key.Algorithm, key.CanSign, key.CanEncrypt));
        Assert.Equal(["ann@example.org"], key.Addresses);
        Assert.InRange(key.ExpiresAt!.Value, Now.AddYears(2).AddMinutes(-1), Now.AddYears(2).AddMinutes(1));
        Assert.Equal(40, key.Fingerprint.Length);

        // Some accounts have no name but their address.
        var nameless = _library.Create("ann@example.org", "ann@example.org", Now, null).Description;
        Assert.Equal(("ann@example.org", true), (nameless.Name, nameless.CanEncrypt));
        Assert.Equal(["ann@example.org"], nameless.Addresses);
    }

    [Fact]
    public void A_key_that_has_ended_can_do_nothing()
    {
        var pair = _library.Create("Ann", "ann@example.org", Now.AddYears(-2), Now.AddYears(-1));
        var key = Assert.Single(_library.ReadPublic(pair.Description.PublicData));
        Assert.Equal((false, false), (key.CanSign, key.CanEncrypt));
    }

    [Fact]
    public void An_exported_key_comes_back_with_its_password_only()
    {
        var pair = _library.Create("Ann", "ann@example.org", Now, null);
        var file = _library.Export(KeyKinds.OpenPgp, pair.Description.PublicData, pair.Secret, "harbour Größe");
        Assert.StartsWith("-----BEGIN PGP PRIVATE KEY BLOCK-----", Encoding.ASCII.GetString(file), StringComparison.Ordinal);
        Assert.Equal(pair.Description.Fingerprint, Assert.Single(_library.ReadPairs(file, "harbour Größe")).Description.Fingerprint);
        Assert.Equal(KeyProblem.WrongPassword, Assert.Throws<KeyException>(() => _library.ReadPairs(file, "harbour")).Problem);
        Assert.Null(Assert.Single(_library.ReadPublic(_library.ExportPublic(KeyKinds.OpenPgp, pair.Description.PublicData))).ExpiresAt);
    }

    [Fact]
    public void A_certificate_is_read_with_the_one_who_issued_it()
    {
        var file = _authority.Issue("Ben Carter", "Ben@example.org");
        var pair = Assert.Single(_library.ReadPairs(file, TestAuthority.Password));
        Assert.Equal((KeyKinds.SecureMime, "Ben Carter", "RSA 2048", "Harbour Trust", true, true),
            (pair.Description.Kind, pair.Description.Name, pair.Description.Algorithm, pair.Description.Issuer, pair.Description.CanSign, pair.Description.CanEncrypt));
        Assert.Equal(["ben@example.org"], pair.Description.Addresses);
        Assert.Equal(KeyProblem.WrongPassword, Assert.Throws<KeyException>(() => _library.ReadPairs(file, "wrong")).Problem);

        var exported = _library.Export(KeyKinds.SecureMime, pair.Description.PublicData, pair.Secret, "another one");
        Assert.Equal(pair.Description.Fingerprint, Assert.Single(_library.ReadPairs(exported, "another one")).Description.Fingerprint);
        Assert.Equal(pair.Description.Fingerprint, Assert.Single(_library.ReadPublic(_library.ExportPublic(KeyKinds.SecureMime, pair.Description.PublicData))).Fingerprint);
    }

    [Fact]
    public void Only_an_authority_that_is_trusted_vouches_for_a_certificate()
    {
        Assert.True(IsVouched(_authority.Issue("Ben", "ben@example.org")));
        Assert.False(IsVouched(new TestAuthority().Issue("Ben", "ben@example.org")));
        Assert.False(IsVouched(_authority.Issue("Ben", "ben@example.org", purpose: TestAuthority.ForServers)));
        Assert.False(_library.IsVouchedFor(KeyKinds.OpenPgp, _library.Create("Ben", "ben@example.org", Now, null).Description.PublicData));

        bool IsVouched(byte[] file) => _library.IsVouchedFor(KeyKinds.SecureMime, Assert.Single(_library.ReadPairs(file, TestAuthority.Password)).Description.PublicData);
    }

    [Fact]
    public void A_certificate_for_a_server_is_no_use_for_mail()
    {
        var key = Assert.Single(_library.ReadPairs(_authority.Issue("Web", "web@example.org", purpose: TestAuthority.ForServers), TestAuthority.Password)).Description;
        Assert.Equal((false, false), (key.CanSign, key.CanEncrypt));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no key at all")]
    [InlineData("-----BEGIN PGP PRIVATE KEY BLOCK-----\n\nAAAA\n-----END PGP PRIVATE KEY BLOCK-----")]
    [InlineData("-----BEGIN CERTIFICATE-----\nAAAA\n-----END CERTIFICATE-----")]
    public void Anything_else_is_refused(string text)
    {
        var file = Encoding.UTF8.GetBytes(text);
        Assert.Empty(_library.ReadPublic(file));
        Assert.Equal(KeyProblem.Unreadable, Assert.Throws<KeyException>(() => _library.ReadPairs(file, "x")).Problem);
    }

    [Fact]
    public void A_public_key_is_no_own_key()
    {
        var pair = _library.Create("Ann", "ann@example.org", Now, null);
        Assert.Equal(KeyProblem.NoSecret, Assert.Throws<KeyException>(() => _library.ReadPairs(pair.Description.PublicData, "")).Problem);
    }

    [Fact]
    public void Damaged_files_never_break_the_reader()
    {
        var random = new Random();
        byte[][] files = [_library.Create("Ann", "ann@example.org", Now, null).Secret, _library.Create("Ann", "ann@example.org", Now, null).Description.PublicData.ToArray(), _authority.Issue("Ben", "ben@example.org")];
        foreach (var file in files)
        {
            for (var round = 0; round < 400; round++)
            {
                var damaged = file[..random.Next(1, file.Length + 1)];
                damaged[random.Next(damaged.Length)] ^= (byte)random.Next(1, 256);
                _library.ReadPublic(damaged);
                try
                {
                    _library.ReadPairs(damaged, TestAuthority.Password);
                }
                catch (KeyException)
                {
                    // That is the only way out.
                }
            }
        }
    }

    [Fact]
    public void A_secret_opens_with_its_passphrase_only()
    {
        byte[] secret = [1, 2, 3, 4, 5];
        var closed = _library.Protect(secret, "correct horse");
        Assert.NotEqual(closed, _library.Protect(secret, "correct horse"));
        Assert.Equal(secret, _library.TryOpen(closed, "correct horse"));
        Assert.Null(_library.TryOpen(closed, "Correct horse"));
        closed[^1] ^= 1;
        Assert.Null(_library.TryOpen(closed, "correct horse"));
        Assert.Null(_library.TryOpen([], "correct horse"));
    }

    [Fact]
    public void The_header_takes_a_short_form_of_the_key()
    {
        var pair = _library.Create("Ann", "ann@example.org", Now.AddMinutes(-1), null);
        var header = _library.WriteAutocrypt(pair.Description.PublicData, "ann@example.org", DateTimeOffset.UtcNow.AddSeconds(2))!;
        Assert.All(header.Split(' '), piece => Assert.InRange(piece.Length, 1, 78));
        Assert.Equal(pair.Description.Fingerprint, _library.ReadAutocrypt(header, "Ann@example.org")!.Fingerprint);
        Assert.Null(_library.WriteAutocrypt(pair.Description.PublicData, "somebody@example.org", Now));

        // The key of somebody else in the message of a third person says nothing.
        Assert.Null(_library.ReadAutocrypt(header, "eve@example.org"));
        Assert.Null(_library.ReadAutocrypt(header.Replace("ann@", "eve@", StringComparison.Ordinal), "eve@example.org"));
        Assert.All(["", "addr=ann@example.org", "addr=ann@example.org; keydata=???", "addr=ann@example.org; keydata=AAAA"], broken => Assert.Null(_library.ReadAutocrypt(broken, "ann@example.org")));
    }
}
