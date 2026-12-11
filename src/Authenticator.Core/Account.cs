namespace Authenticator.Core;

public sealed class Account
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Issuer { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Base32 shared secret, normalized (uppercase, no spaces/padding).</summary>
    public string Secret { get; set; } = "";
    public OtpAlgorithm Algorithm { get; set; } = OtpAlgorithm.Sha1;
    public int Digits { get; set; } = 6;
    public int Period { get; set; } = 30;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public string GenerateCode(DateTimeOffset now)
        => Totp.Compute(Base32.Decode(Secret), now, Period, Digits, Algorithm);

    /// <summary>Normalizes the secret and throws <see cref="FormatException"/> with a user-facing message if invalid.</summary>
    public void Validate()
    {
        Issuer = Issuer.Trim();
        Name = Name.Trim();
        Secret = Base32.Normalize(Secret);
        if (Issuer.Length == 0 && Name.Length == 0) throw new FormatException("Enter an issuer or an account name.");
        Base32.Decode(Secret); // throws on bad input
        if (Digits is < 6 or > 8) throw new FormatException("Digits must be 6, 7 or 8.");
        if (Period is < 1 or > 600) throw new FormatException("Period must be between 1 and 600 seconds.");
    }

    public Account Clone() => (Account)MemberwiseClone();
}
