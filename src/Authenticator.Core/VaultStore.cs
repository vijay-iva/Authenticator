using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Authenticator.Core;

internal static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
    };
}

/// <summary>
/// Stores accounts on disk encrypted with Windows DPAPI (CurrentUser scope):
/// the file can only be decrypted by the same Windows user on the same machine.
/// </summary>
public sealed class VaultStore
{
    private static readonly byte[] Entropy = "IvaAuthenticator.Vault.v1"u8.ToArray();

    public string FilePath { get; }

    public VaultStore(string? filePath = null)
    {
        FilePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IvaAuthenticator", "vault.dat");
    }

    public List<Account> Load()
    {
        if (!File.Exists(FilePath)) return new();
        var encrypted = File.ReadAllBytes(FilePath);
        var plain = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
        try
        {
            return JsonSerializer.Deserialize<List<Account>>(plain, Json.Options) ?? new();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public void Save(IEnumerable<Account> accounts)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var plain = JsonSerializer.SerializeToUtf8Bytes(accounts.ToList(), Json.Options);
        byte[] encrypted;
        try
        {
            encrypted = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }

        // Write to a temp file then swap, keeping the previous vault as .bak.
        var temp = FilePath + ".tmp";
        File.WriteAllBytes(temp, encrypted);
        if (File.Exists(FilePath))
            File.Replace(temp, FilePath, FilePath + ".bak", ignoreMetadataErrors: true);
        else
            File.Move(temp, FilePath);
    }
}
