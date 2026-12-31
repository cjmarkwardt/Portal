namespace Markwardt.Portal;

/// <summary>
/// The stored avatars.
/// </summary>
internal interface IAvatarStore
{
    /// <summary>Gets how large an avatar may be, in bytes.</summary>
    int MaximumBytes { get; }

    /// <summary>Finds the avatar of a user.</summary>
    Task<StoredAvatar?> Find(string userId, CancellationToken cancellation = default);

    /// <summary>Saves a square, small PNG, JPEG or WebP picture as a user's avatar.</summary>
    /// <exception cref="PortalException">It is no such picture.</exception>
    Task Set(string userId, ReadOnlyMemory<byte> image, CancellationToken cancellation = default);

    /// <summary>Removes the avatar of a user.</summary>
    Task Remove(string userId, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AvatarStore(IDatabase database) : IAvatarStore
{
    /// <inheritdoc />
    public int MaximumBytes { get; } = 200 * 1024;

    /// <inheritdoc />
    public async Task<StoredAvatar?> Find(string userId, CancellationToken cancellation = default)
        => (await database.Query(
            "SELECT type, version, image FROM avatars WHERE user_id = $user",
            row => new StoredAvatar { Type = row.GetString(0), Version = row.GetString(1), Image = (byte[])row.GetValue(2) },
            [("$user", userId)],
            cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task Set(string userId, ReadOnlyMemory<byte> image, CancellationToken cancellation = default)
    {
        if (image.Length > MaximumBytes || Picture.Read(image.Span) is not { } picture || picture.Width != picture.Height || picture.Width is < 16 or > 512)
        {
            throw new PortalException($"An avatar is a square PNG, JPEG or WebP picture of 16 to 512 pixels, and at most {MaximumBytes / 1024} KB.");
        }

        await database.Execute(
            "INSERT OR REPLACE INTO avatars(user_id, version, type, image) VALUES($user, $version, $type, $image)",
            [("$user", userId), ("$version", Convert.ToHexStringLower(SHA256.HashData(image.Span))[..16]), ("$type", picture.Type), ("$image", image.ToArray())],
            cancellation);
    }

    /// <inheritdoc />
    public async Task Remove(string userId, CancellationToken cancellation = default)
        => await database.Execute("DELETE FROM avatars WHERE user_id = $user", [("$user", userId)], cancellation);
}
