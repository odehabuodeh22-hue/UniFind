using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;
using UniFind.Services;

namespace UniFind.Services;

public sealed class Argon2Hasher : ISecretHasher
{
    public string Hash(string secret)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Compute(secret, salt);
        return $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public bool Verify(string secret, string stored)
    {
        var parts = stored.Split('.');
        if (parts.Length != 2) return false;
        try
        {
            var salt = Convert.FromBase64String(parts[0]);
            var expected = Convert.FromBase64String(parts[1]);
            // Reject malformed/legacy payloads before invoking the relatively expensive KDF.
            if (salt.Length != 16 || expected.Length != 32) return false;
            return CryptographicOperations.FixedTimeEquals(Compute(secret, salt), expected);
        }
        catch (FormatException) { return false; }
        catch (ArgumentException) { return false; }
    }

    private static byte[] Compute(string secret, byte[] salt)
    {
        using var argon = new Argon2id(Encoding.UTF8.GetBytes(secret))
        {
            Salt = salt,
            DegreeOfParallelism = 2,
            MemorySize = 19456,
            Iterations = 2
        };
        return argon.GetBytes(32);
    }
}
