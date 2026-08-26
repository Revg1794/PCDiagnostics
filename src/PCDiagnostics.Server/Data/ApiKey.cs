using System.Security.Cryptography;
using System.Text;

namespace PCDiagnostics.Server.Data;

/// <summary>Generates and verifies per-machine API keys. The plaintext key is shown once at creation; only its hash is stored.</summary>
public static class ApiKey
{
    public static (string PlaintextKey, string Hash) Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        var plaintext = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return (plaintext, Hash(plaintext));
    }

    public static string Hash(string plaintextKey) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(plaintextKey)));
}
