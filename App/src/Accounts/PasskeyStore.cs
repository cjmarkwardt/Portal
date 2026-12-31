namespace Markwardt.Portal;

/// <summary>
/// The stored passkeys, each named by its credential.
/// </summary>
internal interface IPasskeyStore
{
    /// <summary>Lists the passkeys of a user, the oldest first.</summary>
    Task<IReadOnlyList<UserPasskeyInfo>> List(string userId, CancellationToken cancellation = default);

    /// <summary>Finds whose a passkey is.</summary>
    Task<string?> Owner(ReadOnlyMemory<byte> credential, CancellationToken cancellation = default);

    /// <summary>Saves a passkey of a user: a new one, or what changed with a use of one.</summary>
    Task Save(string userId, UserPasskeyInfo passkey, CancellationToken cancellation = default);

    /// <summary>Renames a passkey of a user.</summary>
    Task Rename(string userId, ReadOnlyMemory<byte> credential, string name, CancellationToken cancellation = default);

    /// <summary>Removes a passkey of a user.</summary>
    Task Delete(string userId, ReadOnlyMemory<byte> credential, CancellationToken cancellation = default);

    /// <summary>Removes every passkey of a user.</summary>
    Task DeleteAll(string userId, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class PasskeyStore(IDatabase database) : IPasskeyStore
{
    /// <inheritdoc />
    public Task<IReadOnlyList<UserPasskeyInfo>> List(string userId, CancellationToken cancellation = default)
        => database.Query(
            "SELECT id, name, public_key, created, sign_count, transports, user_verified, backup_eligible, backed_up, attestation, client_data FROM passkeys WHERE user_id = $user ORDER BY created, rowid",
            row => new UserPasskeyInfo(
                Convert.FromHexString(row.GetString(0)),
                (byte[])row.GetValue(2),
                DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(3)),
                (uint)row.GetInt64(4),
                row.GetString(5).Split(',', StringSplitOptions.RemoveEmptyEntries),
                row.GetBoolean(6),
                row.GetBoolean(7),
                row.GetBoolean(8),
                (byte[])row.GetValue(9),
                (byte[])row.GetValue(10))
            {
                Name = row.GetString(1),
            },
            [("$user", userId)],
            cancellation);

    /// <inheritdoc />
    public Task<string?> Owner(ReadOnlyMemory<byte> credential, CancellationToken cancellation = default)
        => database.Scalar<string>("SELECT user_id FROM passkeys WHERE id = $id", [("$id", Id(credential))], cancellation);

    /// <inheritdoc />
    public async Task Save(string userId, UserPasskeyInfo passkey, CancellationToken cancellation = default)
        => await database.Execute(
            """
            INSERT INTO passkeys(id, user_id, name, public_key, created, sign_count, transports, user_verified, backup_eligible, backed_up, attestation, client_data)
            VALUES($id, $user, $name, $key, $created, $count, $transports, $verified, $eligible, $backed, $attestation, $client)
            ON CONFLICT(id) DO UPDATE SET sign_count = excluded.sign_count, user_verified = excluded.user_verified, backed_up = excluded.backed_up WHERE passkeys.user_id = excluded.user_id
            """,
            [
                ("$id", Id(passkey.CredentialId)), ("$user", userId), ("$name", passkey.Name ?? string.Empty), ("$key", passkey.PublicKey), ("$created", passkey.CreatedAt.ToUnixTimeSeconds()),
                ("$count", (long)passkey.SignCount), ("$transports", string.Join(',', passkey.Transports ?? [])), ("$verified", passkey.IsUserVerified), ("$eligible", passkey.IsBackupEligible),
                ("$backed", passkey.IsBackedUp), ("$attestation", passkey.AttestationObject), ("$client", passkey.ClientDataJson),
            ],
            cancellation);

    /// <inheritdoc />
    public async Task Rename(string userId, ReadOnlyMemory<byte> credential, string name, CancellationToken cancellation = default)
        => await database.Execute("UPDATE passkeys SET name = $name WHERE id = $id AND user_id = $user", [("$id", Id(credential)), ("$user", userId), ("$name", name)], cancellation);

    /// <inheritdoc />
    public async Task Delete(string userId, ReadOnlyMemory<byte> credential, CancellationToken cancellation = default)
        => await database.Execute("DELETE FROM passkeys WHERE id = $id AND user_id = $user", [("$id", Id(credential)), ("$user", userId)], cancellation);

    /// <inheritdoc />
    public async Task DeleteAll(string userId, CancellationToken cancellation = default)
        => await database.Execute("DELETE FROM passkeys WHERE user_id = $user", [("$user", userId)], cancellation);

    private string Id(ReadOnlyMemory<byte> credential)
        => Convert.ToHexString(credential.Span);
}
