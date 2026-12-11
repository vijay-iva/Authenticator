using System.Text;
using Authenticator.Core;

namespace Authenticator.Tests;

public class TotpTests
{
    private static readonly byte[] Sha1Seed = Encoding.ASCII.GetBytes("12345678901234567890");
    private static readonly byte[] Sha256Seed = Encoding.ASCII.GetBytes("12345678901234567890123456789012");
    private static readonly byte[] Sha512Seed = Encoding.ASCII.GetBytes("1234567890123456789012345678901234567890123456789012345678901234");

    // RFC 6238 Appendix B
    [Theory]
    [InlineData(59L, "94287082", "46119246", "90693936")]
    [InlineData(1111111109L, "07081804", "68084774", "25091201")]
    [InlineData(1111111111L, "14050471", "67062674", "99943326")]
    [InlineData(1234567890L, "89005924", "91819424", "93441116")]
    [InlineData(2000000000L, "69279037", "90698825", "38618901")]
    [InlineData(20000000000L, "65353130", "77737706", "47863826")]
    public void Rfc6238Vectors(long unix, string sha1, string sha256, string sha512)
    {
        var t = DateTimeOffset.FromUnixTimeSeconds(unix);
        Assert.Equal(sha1, Totp.Compute(Sha1Seed, t, 30, 8, OtpAlgorithm.Sha1));
        Assert.Equal(sha256, Totp.Compute(Sha256Seed, t, 30, 8, OtpAlgorithm.Sha256));
        Assert.Equal(sha512, Totp.Compute(Sha512Seed, t, 30, 8, OtpAlgorithm.Sha512));
    }

    // RFC 4226 Appendix D
    [Theory]
    [InlineData(0, "755224")] [InlineData(1, "287082")] [InlineData(2, "359152")]
    [InlineData(3, "969429")] [InlineData(4, "338314")] [InlineData(5, "254676")]
    [InlineData(6, "287922")] [InlineData(7, "162583")] [InlineData(8, "399871")]
    [InlineData(9, "520489")]
    public void Rfc4226Vectors(long counter, string expected)
        => Assert.Equal(expected, Totp.Hotp(Sha1Seed, counter, 6));

    [Fact]
    public void SecondsRemainingCountsDown()
    {
        Assert.Equal(30, Totp.SecondsRemaining(DateTimeOffset.FromUnixTimeSeconds(60), 30));
        Assert.Equal(1, Totp.SecondsRemaining(DateTimeOffset.FromUnixTimeSeconds(89), 30));
    }
}

public class Base32Tests
{
    // RFC 4648 §10 (without padding)
    [Theory]
    [InlineData("", "")] [InlineData("f", "MY")] [InlineData("fo", "MZXQ")]
    [InlineData("foo", "MZXW6")] [InlineData("foob", "MZXW6YQ")]
    [InlineData("fooba", "MZXW6YTB")] [InlineData("foobar", "MZXW6YTBOI")]
    public void Rfc4648Vectors(string plain, string encoded)
    {
        Assert.Equal(encoded, Base32.Encode(Encoding.ASCII.GetBytes(plain)));
        if (plain.Length > 0) Assert.Equal(plain, Encoding.ASCII.GetString(Base32.Decode(encoded)));
    }

    [Fact]
    public void DecodeIsLenientAboutFormatting()
        => Assert.Equal("foobar", Encoding.ASCII.GetString(Base32.Decode("mzxw 6ytb-oi======")));

    [Fact]
    public void DecodeRejectsInvalidCharacters()
        => Assert.Throws<FormatException>(() => Base32.Decode("ABC1"));
}

public class OtpAuthUriTests
{
    [Fact]
    public void ParsesStandardUri()
    {
        var a = OtpAuthUri.Parse("otpauth://totp/ACME%20Co:john.doe@email.com?secret=HXDMVJECJJWSRB3HWIZR4IFUGFTMXBOZ&issuer=ACME%20Co&algorithm=SHA256&digits=8&period=60");
        Assert.Equal("ACME Co", a.Issuer);
        Assert.Equal("john.doe@email.com", a.Name);
        Assert.Equal("HXDMVJECJJWSRB3HWIZR4IFUGFTMXBOZ", a.Secret);
        Assert.Equal(OtpAlgorithm.Sha256, a.Algorithm);
        Assert.Equal(8, a.Digits);
        Assert.Equal(60, a.Period);
    }

    [Fact]
    public void FallsBackToLabelIssuerAndDefaults()
    {
        var a = OtpAuthUri.Parse("otpauth://totp/Example:alice@google.com?secret=jbswy3dpehpk3pxp");
        Assert.Equal("Example", a.Issuer);
        Assert.Equal("alice@google.com", a.Name);
        Assert.Equal("JBSWY3DPEHPK3PXP", a.Secret);
        Assert.Equal((OtpAlgorithm.Sha1, 6, 30), (a.Algorithm, a.Digits, a.Period));
    }

    [Fact]
    public void RoundTrips()
    {
        var original = OtpAuthUri.Parse("otpauth://totp/My%20Bank:me%40x.com?secret=JBSWY3DPEHPK3PXP&issuer=My%20Bank&digits=7");
        var again = OtpAuthUri.Parse(OtpAuthUri.Build(original));
        Assert.Equal((original.Issuer, original.Name, original.Secret, original.Digits), (again.Issuer, again.Name, again.Secret, again.Digits));
    }

    [Theory]
    [InlineData("otpauth://hotp/x?secret=JBSWY3DPEHPK3PXP&counter=1")]
    [InlineData("otpauth-migration://offline?data=abc")]
    [InlineData("https://example.com")]
    [InlineData("otpauth://totp/x?issuer=y")]
    public void RejectsUnsupported(string uri)
        => Assert.Throws<FormatException>(() => OtpAuthUri.Parse(uri));
}

public class StorageTests
{
    private static List<Account> Sample() => new()
    {
        new Account { Issuer = "GitHub", Name = "me", Secret = "JBSWY3DPEHPK3PXP" },
        new Account { Issuer = "AWS", Name = "root", Secret = "HXDMVJECJJWSRB3HWIZR4IFUGFTMXBOZ", Algorithm = OtpAlgorithm.Sha512, Digits = 8 },
    };

    [Fact]
    public void VaultRoundTripsAndIsNotPlaintext()
    {
        var dir = Path.Combine(Path.GetTempPath(), "authtest-" + Guid.NewGuid());
        try
        {
            var store = new VaultStore(Path.Combine(dir, "vault.dat"));
            store.Save(Sample());
            store.Save(Sample()); // exercises the replace + .bak path
            Assert.DoesNotContain("JBSWY3DPEHPK3PXP", File.ReadAllText(store.FilePath));
            var loaded = store.Load();
            Assert.Equal(2, loaded.Count);
            Assert.Equal(OtpAlgorithm.Sha512, loaded[1].Algorithm);
            Assert.True(File.Exists(store.FilePath + ".bak"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void BackupRoundTripsAndRejectsWrongPassword()
    {
        var json = Backup.Export(Sample(), "correct horse");
        Assert.DoesNotContain("JBSWY3DPEHPK3PXP", json);
        var loaded = Backup.Import(json, "correct horse");
        Assert.Equal("AWS", loaded[1].Issuer);
        Assert.Throws<FormatException>(() => Backup.Import(json, "wrong"));
    }
}
