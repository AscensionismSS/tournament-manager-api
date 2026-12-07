using System.Security.Cryptography;
using System.Text;

namespace Identity.Infrastructure.Security;

/// <summary>
/// Utilitário de proteção em repouso para tokens sensíveis usando SHA-256 para busca determinística
/// e AES-GCM (AEAD) para cifragem autenticada com chave derivada do segredo da aplicação.
/// </summary>
public static class TokenProtectionHelper
{
    private const string Prefix = "v1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public static byte[] DeriveKey(string masterSecret)
    {
        var secretBytes = Encoding.UTF8.GetBytes(masterSecret);
        var infoBytes = Encoding.UTF8.GetBytes("TournamentCreator.AccountRecoveryToken.AesGcm.v1");
        return HMACSHA256.HashData(secretBytes, infoBytes);
    }

    public static string ComputeLookupHash(string rawToken)
    {
        var normalized = rawToken.Trim().ToLowerInvariant();
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    public static string Protect(string rawToken, byte[] key)
    {
        if (string.IsNullOrWhiteSpace(rawToken) || rawToken.StartsWith(Prefix, StringComparison.Ordinal))
            return rawToken;

        var normalized = rawToken.Trim().ToLowerInvariant();
        var lookupHash = ComputeLookupHash(normalized);
        var plainBytes = Encoding.UTF8.GetBytes(normalized);

        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

        var payload = new byte[NonceSize + TagSize + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, payload, 0, NonceSize);
        Buffer.BlockCopy(tag, 0, payload, NonceSize, TagSize);
        Buffer.BlockCopy(cipherBytes, 0, payload, NonceSize + TagSize, cipherBytes.Length);

        return $"{Prefix}{lookupHash}:{Convert.ToBase64String(payload)}";
    }

    public static string Unprotect(string storedValue, byte[] key)
    {
        if (string.IsNullOrWhiteSpace(storedValue) || !storedValue.StartsWith(Prefix, StringComparison.Ordinal))
            return storedValue;

        var rest = storedValue[Prefix.Length..];
        var colonIdx = rest.IndexOf(':');
        if (colonIdx <= 0 || colonIdx >= rest.Length - 1)
            return storedValue;

        try
        {
            var payload = Convert.FromBase64String(rest[(colonIdx + 1)..]);
            if (payload.Length < NonceSize + TagSize)
                return storedValue;

            var nonce = payload.AsSpan(0, NonceSize);
            var tag = payload.AsSpan(NonceSize, TagSize);
            var cipherBytes = payload.AsSpan(NonceSize + TagSize);
            var plainBytes = new byte[cipherBytes.Length];

            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(nonce, cipherBytes, tag, plainBytes);

            return Encoding.UTF8.GetString(plainBytes);
        }
        catch (CryptographicException)
        {
            return storedValue;
        }
        catch (FormatException)
        {
            return storedValue;
        }
    }
}
