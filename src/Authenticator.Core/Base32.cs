using System.Text;

namespace Authenticator.Core;

/// <summary>RFC 4648 Base32 (the encoding used for TOTP shared secrets).</summary>
public static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>Uppercases and strips spaces, dashes and '=' padding so user-typed secrets are accepted.</summary>
    public static string Normalize(string input)
    {
        var sb = new StringBuilder(input.Length);
        foreach (var c in input)
        {
            if (char.IsWhiteSpace(c) || c == '-' || c == '=') continue;
            sb.Append(char.ToUpperInvariant(c));
        }
        return sb.ToString();
    }

    public static byte[] Decode(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var clean = Normalize(input);
        if (clean.Length == 0) throw new FormatException("The secret key is empty.");

        var output = new List<byte>(clean.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var c in clean)
        {
            int value = Alphabet.IndexOf(c);
            if (value < 0) throw new FormatException($"The secret key contains an invalid character '{c}'. Only A-Z and 2-7 are allowed.");
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                output.Add((byte)(buffer >> bits));
                buffer &= (1 << bits) - 1;
            }
        }
        if (output.Count == 0) throw new FormatException("The secret key is too short.");
        return output.ToArray();
    }

    public static string Encode(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                sb.Append(Alphabet[(buffer >> bits) & 31]);
            }
            buffer &= (1 << bits) - 1;
        }
        if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }
}
