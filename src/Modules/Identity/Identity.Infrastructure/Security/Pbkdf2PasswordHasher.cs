using System.Security.Cryptography;
using Identity.Application.Common.Interfaces;

namespace Identity.Infrastructure.Security;

public class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const int SaltSize = 16; // 128 bits
    private const int KeySize = 32;  // 256 bits
    private const int Iterations = 600_000;
    private const int MaxPasswordLength = 1024;
    private static readonly HashAlgorithmName HashAlgorithm = HashAlgorithmName.SHA256;
    private const char SegmentDelimiter = ':';

    public string HashPassword(string plainPassword)
    {
        if (string.IsNullOrEmpty(plainPassword) || plainPassword.Length > MaxPasswordLength)
        {
            throw new ArgumentException($"A senha deve ter entre 1 e {MaxPasswordLength} caracteres.", nameof(plainPassword));
        }

        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(
            plainPassword,
            salt,
            Iterations,
            HashAlgorithm,
            KeySize);

        return string.Join(
            SegmentDelimiter,
            Convert.ToHexString(hash),
            Convert.ToHexString(salt),
            Iterations,
            HashAlgorithm);
    }

    public bool VerifyPassword(string plainPassword, string passwordHash)
    {
        if (string.IsNullOrEmpty(plainPassword) ||
            plainPassword.Length > MaxPasswordLength ||
            string.IsNullOrWhiteSpace(passwordHash))
        {
            return false;
        }

        string[] segments = passwordHash.Split(SegmentDelimiter);
        if (segments.Length != 4)
        {
            return false;
        }

        if (!int.TryParse(segments[2], out int iterations) || iterations < 10_000 || iterations > 5_000_000)
        {
            return false;
        }

        if (!TryResolveAllowedAlgorithm(segments[3], out var algorithm))
        {
            return false;
        }

        byte[] hash;
        byte[] salt;
        try
        {
            hash = Convert.FromHexString(segments[0]);
            salt = Convert.FromHexString(segments[1]);
        }
        catch (FormatException)
        {
            return false;
        }

        if (hash.Length == 0 || salt.Length == 0)
        {
            return false;
        }

        byte[] inputHash = Rfc2898DeriveBytes.Pbkdf2(
            plainPassword,
            salt,
            iterations,
            algorithm,
            hash.Length);

        return CryptographicOperations.FixedTimeEquals(hash, inputHash);
    }

    private static bool TryResolveAllowedAlgorithm(string algorithmName, out HashAlgorithmName algorithm)
    {
        if (string.Equals(algorithmName, HashAlgorithmName.SHA256.Name, StringComparison.OrdinalIgnoreCase))
        {
            algorithm = HashAlgorithmName.SHA256;
            return true;
        }

        if (string.Equals(algorithmName, HashAlgorithmName.SHA384.Name, StringComparison.OrdinalIgnoreCase))
        {
            algorithm = HashAlgorithmName.SHA384;
            return true;
        }

        if (string.Equals(algorithmName, HashAlgorithmName.SHA512.Name, StringComparison.OrdinalIgnoreCase))
        {
            algorithm = HashAlgorithmName.SHA512;
            return true;
        }

        algorithm = default;
        return false;
    }

    public bool NeedsRehash(string passwordHash)
    {
        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            return false;
        }

        string[] segments = passwordHash.Split(SegmentDelimiter);
        if (segments.Length != 4)
        {
            return true;
        }

        return !int.TryParse(segments[2], out int iterations)
            || iterations < Iterations
            || !string.Equals(segments[3], HashAlgorithm.Name, StringComparison.OrdinalIgnoreCase);
    }
}
