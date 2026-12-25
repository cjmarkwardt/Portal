namespace Markwardt.Portal;

/// <summary>
/// Hashes and checks passwords.
/// </summary>
internal interface IPasswords
{
    /// <summary>Gets the fewest characters a password may have.</summary>
    int MinimumLength { get; }

    /// <summary>Tells why a password may not be used, or <see langword="null" /> when it may.</summary>
    string? Problem(string password);

    /// <summary>Hashes a password.</summary>
    string Hash(string password);

    /// <summary>Checks a password; without a hash it takes as long and fails, so that timing does not tell which accounts exist.</summary>
    bool Verify(string? hash, string password);
}

/// <inheritdoc />
internal sealed class Passwords : IPasswords
{
    private readonly PasswordHasher<object> hasher = new();

    private string? decoy;

    /// <inheritdoc />
    public int MinimumLength { get; } = 12;

    /// <inheritdoc />
    public string? Problem(string password)
        => password.Length < MinimumLength ? $"The password needs at least {MinimumLength} characters."
            : password.Length > 200 ? "The password can have at most 200 characters."
            : null;

    /// <inheritdoc />
    public string Hash(string password)
        => hasher.HashPassword(this, password);

    /// <inheritdoc />
    public bool Verify(string? hash, string password)
    {
        if (password.Length > 200)
        {
            return false;
        }

        if (hash is null)
        {
            decoy ??= Hash(Secrets.New());
            hasher.VerifyHashedPassword(this, decoy, password);
            return false;
        }

        return hasher.VerifyHashedPassword(this, hash, password) != PasswordVerificationResult.Failed;
    }
}
