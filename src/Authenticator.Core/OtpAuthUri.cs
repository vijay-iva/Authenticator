namespace Authenticator.Core;

/// <summary>Parses and builds otpauth://totp/... URIs (the format inside setup QR codes).</summary>
public static class OtpAuthUri
{
    private const string Prefix = "otpauth://";

    public static Account Parse(string text)
    {
        text = (text ?? "").Trim();
        if (text.StartsWith("otpauth-migration://", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("This is a Google Authenticator bulk-export code, which isn't supported. Add accounts from their individual setup QR codes instead.");
        if (!text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            throw new FormatException("That isn't an otpauth:// link.");

        var rest = text[Prefix.Length..];
        int slash = rest.IndexOf('/');
        if (slash < 0) throw new FormatException("The otpauth link is missing its label.");
        var type = rest[..slash];
        if (type.Equals("hotp", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("Counter-based (HOTP) accounts aren't supported, only time-based (TOTP).");
        if (!type.Equals("totp", StringComparison.OrdinalIgnoreCase))
            throw new FormatException($"Unknown OTP type '{type}'.");

        rest = rest[(slash + 1)..];
        int q = rest.IndexOf('?');
        var label = Unescape(q < 0 ? rest : rest[..q]);
        var query = ParseQuery(q < 0 ? "" : rest[(q + 1)..]);

        string labelIssuer = "", name = label;
        int colon = label.IndexOf(':');
        if (colon >= 0)
        {
            labelIssuer = label[..colon].Trim();
            name = label[(colon + 1)..].Trim();
        }

        if (!query.TryGetValue("secret", out var secret) || secret.Length == 0)
            throw new FormatException("The otpauth link has no secret.");

        var account = new Account
        {
            Issuer = query.TryGetValue("issuer", out var issuer) && issuer.Length > 0 ? issuer : labelIssuer,
            Name = name,
            Secret = secret,
        };

        if (query.TryGetValue("algorithm", out var alg))
        {
            account.Algorithm = alg.ToUpperInvariant() switch
            {
                "SHA1" => OtpAlgorithm.Sha1,
                "SHA256" => OtpAlgorithm.Sha256,
                "SHA512" => OtpAlgorithm.Sha512,
                _ => throw new FormatException($"Unsupported algorithm '{alg}'."),
            };
        }
        if (query.TryGetValue("digits", out var digits))
            account.Digits = int.TryParse(digits, out var d) ? d : throw new FormatException("Invalid digits value.");
        if (query.TryGetValue("period", out var period))
            account.Period = int.TryParse(period, out var p) ? p : throw new FormatException("Invalid period value.");

        account.Validate();
        return account;
    }

    public static string Build(Account a)
    {
        var label = a.Issuer.Length > 0 ? $"{Uri.EscapeDataString(a.Issuer)}:{Uri.EscapeDataString(a.Name)}" : Uri.EscapeDataString(a.Name);
        var uri = $"otpauth://totp/{label}?secret={a.Secret}";
        if (a.Issuer.Length > 0) uri += $"&issuer={Uri.EscapeDataString(a.Issuer)}";
        uri += $"&algorithm={a.Algorithm.ToString().ToUpperInvariant()}&digits={a.Digits}&period={a.Period}";
        return uri;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            var key = Unescape(eq < 0 ? part : part[..eq]);
            var value = eq < 0 ? "" : Unescape(part[(eq + 1)..]).Trim();
            result.TryAdd(key, value);
        }
        return result;
    }

    private static string Unescape(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));
}
