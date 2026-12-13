namespace UserManagement.Infrastructure.Authentication.Passwords;
/// <summary>
/// PBKDF2-based password hasher using RFC 2898 (Rfc2898DeriveBytes) with a per-password random salt.
/// 
/// PBKDF2 is a standard key-derivation function designed for securely storing passwords by applying
/// many iterations of HMAC (here SHA-256). The high iteration count makes brute-force and dictionary
/// attacks significantly more expensive than fast hashes.
///
/// The resulting hash is stored in a self-describing format:
/// "PBKDF2$<iterations>$<saltBase64>$<hashBase64>"
/// which enables verification later without additional metadata and allows future iteration tuning.
/// 
/// Verification re-derives the hash using the stored salt and iteration count and compares it using
/// a constant-time comparison to reduce timing-attack risk.
/// </summary>
public class PasswordHasher : IPasswordHasher
{
  private const int SaltSize = 16;
  private const int KeySize = 32;
  private const int Iterations = 600_000;
  private const int MaximumIterations = 1_000_000;
  private const int MaximumStoredHashLength = 128;
  private static readonly byte[] DummySalt = new byte[SaltSize];

  private const string Prefix = "PBKDF2";
  private const char Sep = '$';

  public string Hash(string password)
  {
    if (string.IsNullOrWhiteSpace(password))
      throw new ArgumentException("Password must not be empty.", nameof(password));

    var salt = RandomNumberGenerator.GetBytes(SaltSize);
    var hash = Rfc2898DeriveBytes.Pbkdf2(
      password: password,
      salt: salt,
      iterations: Iterations,
      hashAlgorithm: HashAlgorithmName.SHA256,
      outputLength: KeySize);

    return string.Join(Sep, Prefix, Iterations.ToString(CultureInfo.InvariantCulture),
      Convert.ToBase64String(salt), Convert.ToBase64String(hash));
  }

  public bool Verify(string password, string? storedHash)
  {
    if (string.IsNullOrWhiteSpace(password))
    {
      return false;
    }

    Span<byte> salt = stackalloc byte[SaltSize];
    Span<byte> expected = stackalloc byte[KeySize];
    Span<byte> actual = stackalloc byte[KeySize];
    int completedIterations = 0;
    if (TryReadHash(storedHash, salt, expected, out int iterations))
    {
      Rfc2898DeriveBytes.Pbkdf2(password.AsSpan(), salt, actual, iterations, HashAlgorithmName.SHA256);
      if (CryptographicOperations.FixedTimeEquals(actual, expected))
      {
        return true;
      }

      completedIterations = iterations;
    }

    // Missing, blocked and incorrect credentials use the same work budget.
    if (completedIterations < MaximumIterations)
    {
      Rfc2898DeriveBytes.Pbkdf2(password.AsSpan(), DummySalt, actual,
        MaximumIterations - completedIterations, HashAlgorithmName.SHA256);
    }

    return false;
  }

  private static bool TryReadHash(string? storedHash, Span<byte> salt, Span<byte> expected, out int iterations)
  {
    iterations = 0;
    if (storedHash is null || storedHash.Length > MaximumStoredHashLength)
    {
      return false;
    }

    var parts = storedHash.Split(Sep);
    return parts.Length == 4 && string.Equals(parts[0], Prefix, StringComparison.Ordinal) &&
      int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out iterations) &&
      iterations is > 0 and <= MaximumIterations &&
      Convert.TryFromBase64String(parts[2], salt, out int saltSize) && saltSize == SaltSize &&
      Convert.TryFromBase64String(parts[3], expected, out int keySize) && keySize == KeySize;
  }
}
