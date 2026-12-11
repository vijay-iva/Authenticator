using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Authenticator.Core;

/// <summary>
/// Password-protected portable backup (PBKDF2-SHA256 + AES-256-GCM), so accounts can be
/// moved to another PC or survive a Windows reinstall (the DPAPI vault cannot).
/// </summary>
public static class Backup
{
    private const string Format = "iva-authenticator-backup";
    private const int Iterations = 600_000;
    private static readonly byte[] AssociatedData = Encoding.UTF8.GetBytes(Format + ".v1");

    private sealed class Envelope
    {
        public string Format { get; set; } = "";
        public int Version { get; set; }
        public string Kdf { get; set; } = "";
        public int Iterations { get; set; }
        public string Salt { get; set; } = "";
        public string Nonce { get; set; } = "";
        public string Tag { get; set; } = "";
        public string Ciphertext { get; set; } = "";
    }

    public static string Export(IEnumerable<Account> accounts, string password)
    {
        if (string.IsNullOrEmpty(password)) throw new ArgumentException("A password is required.", nameof(password));

        var salt = RandomNumberGenerator.GetBytes(16);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        var plain = JsonSerializer.SerializeToUtf8Bytes(accounts.ToList(), Json.Options);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        try
        {
            using var aes = new AesGcm(key, tag.Length);
            aes.Encrypt(nonce, plain, cipher, tag, AssociatedData);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain);
        }

        var envelope = new Envelope
        {
            Format = Format,
            Version = 1,
            Kdf = "PBKDF2-SHA256",
            Iterations = Iterations,
            Salt = Convert.ToBase64String(salt),
            Nonce = Convert.ToBase64String(nonce),
            Tag = Convert.ToBase64String(tag),
            Ciphertext = Convert.ToBase64String(cipher),
        };
        return JsonSerializer.Serialize(envelope, new JsonSerializerOptions { WriteIndented = true });
    }

    public static List<Account> Import(string fileContents, string password)
    {
        Envelope? env;
        try { env = JsonSerializer.Deserialize<Envelope>(fileContents); }
        catch (JsonException) { env = null; }
        if (env is null || env.Format != Format || env.Version != 1)
            throw new FormatException("This file isn't an Authenticator backup.");
        if (env.Iterations is < 100_000 or > 10_000_000)
            throw new FormatException("The backup has invalid key-derivation settings.");

        var salt = Convert.FromBase64String(env.Salt);
        var nonce = Convert.FromBase64String(env.Nonce);
        var tag = Convert.FromBase64String(env.Tag);
        var cipher = Convert.FromBase64String(env.Ciphertext);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, env.Iterations, HashAlgorithmName.SHA256, 32);
        var plain = new byte[cipher.Length];
        try
        {
            using var aes = new AesGcm(key, tag.Length);
            aes.Decrypt(nonce, cipher, tag, plain, AssociatedData);
            var accounts = JsonSerializer.Deserialize<List<Account>>(plain, Json.Options) ?? new();
            foreach (var a in accounts) a.Validate();
            return accounts;
        }
        catch (AuthenticationTagMismatchException)
        {
            throw new FormatException("Wrong password, or the backup file is damaged.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain);
        }
    }
}
