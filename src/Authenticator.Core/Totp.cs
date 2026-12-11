using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Authenticator.Core;

public enum OtpAlgorithm { Sha1, Sha256, Sha512 }

/// <summary>HOTP (RFC 4226) and TOTP (RFC 6238) code generation.</summary>
public static class Totp
{
    public static string Compute(byte[] key, DateTimeOffset time, int period = 30, int digits = 6, OtpAlgorithm algorithm = OtpAlgorithm.Sha1)
    {
        if (period <= 0) throw new ArgumentOutOfRangeException(nameof(period));
        long counter = time.ToUnixTimeSeconds() / period;
        return Hotp(key, counter, digits, algorithm);
    }

    public static string Hotp(byte[] key, long counter, int digits = 6, OtpAlgorithm algorithm = OtpAlgorithm.Sha1)
    {
        if (digits is < 6 or > 8) throw new ArgumentOutOfRangeException(nameof(digits), "Digits must be 6, 7 or 8.");

        Span<byte> message = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(message, counter);

        byte[] hash = algorithm switch
        {
            OtpAlgorithm.Sha1 => HMACSHA1.HashData(key, message),
            OtpAlgorithm.Sha256 => HMACSHA256.HashData(key, message),
            OtpAlgorithm.Sha512 => HMACSHA512.HashData(key, message),
            _ => throw new ArgumentOutOfRangeException(nameof(algorithm)),
        };

        // Dynamic truncation (RFC 4226 §5.3)
        int offset = hash[^1] & 0x0F;
        int binary = ((hash[offset] & 0x7F) << 24)
                   | (hash[offset + 1] << 16)
                   | (hash[offset + 2] << 8)
                   | hash[offset + 3];

        int modulo = digits switch { 6 => 1_000_000, 7 => 10_000_000, _ => 100_000_000 };
        return (binary % modulo).ToString().PadLeft(digits, '0');
    }

    public static int SecondsRemaining(DateTimeOffset now, int period)
        => period - (int)(now.ToUnixTimeSeconds() % period);
}
