namespace Markwardt.Portal;

/// <summary>
/// The accounts and their passkeys as ASP.NET Core's passkey handling reads them. It changes nothing: the portal saves
/// what a ceremony yields itself.
/// </summary>
internal sealed class PasskeyUserStore(IUserStore users, IPasskeyStore passkeys) : IUserPasskeyStore<User>
{
    /// <inheritdoc />
    public Task<User?> FindByIdAsync(string userId, CancellationToken cancellationToken)
        => users.Find(userId, cancellationToken);

    /// <inheritdoc />
    public Task<User?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken)
        => users.FindByEmail(normalizedUserName, cancellationToken);

    /// <inheritdoc />
    public Task<string> GetUserIdAsync(User user, CancellationToken cancellationToken)
        => Task.FromResult(user.Id);

    /// <inheritdoc />
    public Task<string?> GetUserNameAsync(User user, CancellationToken cancellationToken)
        => Task.FromResult<string?>(user.Email);

    /// <inheritdoc />
    public Task<string?> GetNormalizedUserNameAsync(User user, CancellationToken cancellationToken)
        => Task.FromResult<string?>(user.Email);

    /// <inheritdoc />
    public Task<IList<UserPasskeyInfo>> GetPasskeysAsync(User user, CancellationToken cancellationToken)
        => All(user, cancellationToken);

    /// <inheritdoc />
    public async Task<User?> FindByPasskeyIdAsync(byte[] credentialId, CancellationToken cancellationToken)
        => await passkeys.Owner(credentialId, cancellationToken) is { } owner ? await users.Find(owner, cancellationToken) : null;

    /// <inheritdoc />
    public async Task<UserPasskeyInfo?> FindPasskeyAsync(User user, byte[] credentialId, CancellationToken cancellationToken)
        => (await All(user, cancellationToken)).FirstOrDefault(passkey => passkey.CredentialId.AsSpan().SequenceEqual(credentialId));

    /// <inheritdoc />
    public Task SetUserNameAsync(User user, string? userName, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public Task SetNormalizedUserNameAsync(User user, string? normalizedName, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<IdentityResult> CreateAsync(User user, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<IdentityResult> UpdateAsync(User user, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<IdentityResult> DeleteAsync(User user, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public Task AddOrUpdatePasskeyAsync(User user, UserPasskeyInfo passkey, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public Task RemovePasskeyAsync(User user, byte[] credentialId, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private async Task<IList<UserPasskeyInfo>> All(User user, CancellationToken cancellation)
        => [.. await passkeys.List(user.Id, cancellation)];
}
