namespace Markwardt.Portal;

/// <summary>
/// The files of messages: taken in within the daily and weekly limits, taken off before sending and handed out to
/// the two sides of their message.
/// </summary>
internal interface IUploadService
{
    /// <summary>Takes in a file for a message to another account, not yet sent.</summary>
    /// <param name="userId">Who sends it.</param>
    /// <param name="admin">Whether they are an administrator, whom no limit holds.</param>
    /// <param name="otherId">Who it is for.</param>
    /// <param name="name">What the file is called.</param>
    /// <param name="content">The file.</param>
    /// <param name="length">How large it says it is, in bytes.</param>
    /// <param name="address">Where it comes from.</param>
    /// <param name="cancellation">Cancels the upload.</param>
    /// <returns>The file.</returns>
    /// <exception cref="PortalException">It may not be taken.</exception>
    Task<MessageFileRow> Upload(string userId, bool admin, string otherId, string name, Stream content, long length, IPAddress? address, CancellationToken cancellation = default);

    /// <summary>Takes in a file that arrived in parts and lies whole on the disk, by moving it into place.</summary>
    /// <param name="userId">Who sends it.</param>
    /// <param name="admin">Whether they are an administrator, whom no limit holds.</param>
    /// <param name="otherId">Who it is for.</param>
    /// <param name="name">What the file is called.</param>
    /// <param name="path">Where it lies.</param>
    /// <param name="address">Where it comes from.</param>
    /// <param name="cancellation">Cancels it, until the file is moved.</param>
    /// <returns>The file.</returns>
    /// <exception cref="PortalException">It may not be taken.</exception>
    Task<MessageFileRow> Take(string userId, bool admin, string otherId, string name, string path, IPAddress? address, CancellationToken cancellation = default);

    /// <summary>Refuses a file that would not be taken, before any of it arrives in parts.</summary>
    /// <param name="userId">Who sends it.</param>
    /// <param name="admin">Whether they are an administrator, whom no limit holds.</param>
    /// <param name="otherId">Who it is for.</param>
    /// <param name="length">The size of the whole file, in bytes.</param>
    /// <param name="address">Where it comes from.</param>
    /// <param name="cancellation">Cancels the check.</param>
    /// <returns>The folder for its parts, and the most the sender's unfinished files may come to.</returns>
    /// <exception cref="PortalException">It may not be taken.</exception>
    Task<(string Folder, long Allowance)> Prepare(string userId, bool admin, string otherId, long length, IPAddress? address, CancellationToken cancellation = default);

    /// <summary>Removes a file taken off before its message was sent.</summary>
    Task Remove(string userId, string id, CancellationToken cancellation = default);

    /// <summary>Gets the path and name of a file of a message the account sent or received, or has yet to send.</summary>
    /// <exception cref="PortalException">There is none, or it expired.</exception>
    Task<(string Path, string Name)> Find(string userId, string id, CancellationToken cancellation = default);

    /// <summary>Gets the most one file may be, in bytes, or <see langword="null" /> for an administrator.</summary>
    Task<long?> Largest(bool admin, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class UploadService(IDatabase database, IUserStore users, IMessageService messages, IMessagePolicy policy, IMessageFiles files, IPortalAddresses addresses, IAccountGate gate, TimeProvider time) : IUploadService
{
    private readonly int mostWaiting = 20;

    private readonly SemaphoreSlim counting = new(1, 1);

    /// <inheritdoc />
    public async Task<long?> Largest(bool admin, CancellationToken cancellation = default)
        => admin ? null : (await policy.Settings(cancellation)).FileMegabytes * 1024L * 1024;

    /// <inheritdoc />
    public Task<MessageFileRow> Upload(string userId, bool admin, string otherId, string name, Stream content, long length, IPAddress? address, CancellationToken cancellation = default)
        => Keep(userId, admin, otherId, name, length, address, path => Write(path, content, length, cancellation), cancellation);

    /// <inheritdoc />
    public Task<MessageFileRow> Take(string userId, bool admin, string otherId, string name, string path, IPAddress? address, CancellationToken cancellation = default)
        => Keep(
            userId,
            admin,
            otherId,
            name,
            new FileInfo(path).Length,
            address,
            target =>
            {
                // Copied only where the two are on different drives.
                File.Move(path, target);

                // Nothing is given up from here on, as the file could not be handed over again.
                return Task.FromResult(CancellationToken.None);
            },
            cancellation);

    /// <inheritdoc />
    public async Task<(string Folder, long Allowance)> Prepare(string userId, bool admin, string otherId, long length, IPAddress? address, CancellationToken cancellation = default)
    {
        await Admit(userId, admin, otherId, length, cancellation);
        long left = await Left(userId, admin, From(address), length, cancellation);
        return (files.Parts(), left);
    }

    /// <inheritdoc />
    public async Task Remove(string userId, string id, CancellationToken cancellation = default)
    {
        using IDisposable pass = await gate.Enter(cancellation);
        if (await database.Execute("DELETE FROM message_files WHERE id = $id AND user_id = $user AND message_id IS NULL", [("$id", id), ("$user", userId)], cancellation) > 0)
        {
            files.Delete(id);
        }
    }

    /// <inheritdoc />
    public async Task<(string Path, string Name)> Find(string userId, string id, CancellationToken cancellation = default)
    {
        (string Name, long? Expires) found = (await database.Query(
            """
            SELECT f.name, f.expires FROM message_files f LEFT JOIN messages m ON m.id = f.message_id
            WHERE f.id = $id AND ((f.message_id IS NULL AND f.user_id = $user) OR m.sender_id = $user OR m.recipient_id = $user)
            """,
            row => (row.GetString(0), row.IsDBNull(1) ? (long?)null : row.GetInt64(1)),
            [("$id", id), ("$user", userId)],
            cancellation)).FirstOrDefault();
        if (found.Name is null)
        {
            throw new PortalException("There is no such file.");
        }

        string path = files.Path(id);
        return found.Expires <= time.GetUtcNow().ToUnixTimeSeconds() || !File.Exists(path)
            ? throw new PortalException("That file has expired.")
            : (path, found.Name);
    }

    // Takes in a file that is put in its place one way or the other, which also says what may still cancel it then.
    private async Task<MessageFileRow> Keep(string userId, bool admin, string otherId, string name, long length, IPAddress? address, Func<string, Task<CancellationToken>> put, CancellationToken cancellation)
    {
        string title = Name(name);
        await Admit(userId, admin, otherId, length, cancellation);
        long? reservation = null;
        string id = Secrets.New();
        string path = files.Path(id);
        bool kept = false;
        try
        {
            reservation = await Reserve(userId, admin, address, length, cancellation);
            cancellation = await put(path);
            using (await gate.Enter(cancellation))
            {
                // The account may have been deleted while the file arrived.
                if (await users.Find(userId, cancellation) is not { IsActive: true })
                {
                    throw new PortalException("Log in and try again.");
                }

                await database.Execute(
                    "INSERT INTO message_files(id, user_id, name, size, created) VALUES($id, $user, $name, $size, $now)",
                    [("$id", id), ("$user", userId), ("$name", title), ("$size", length), ("$now", time.GetUtcNow().ToUnixTimeSeconds())],
                    cancellation);
            }

            kept = true;
            return new MessageFileRow { Id = id, Name = title, Size = length };
        }
        finally
        {
            if (!kept)
            {
                File.Delete(path);

                // What did not arrive does not count.
                if (reservation is { } held)
                {
                    await database.Execute("DELETE FROM message_uploads WHERE id = $id", [("$id", held)], CancellationToken.None);
                }
            }
        }
    }

    private async Task<CancellationToken> Write(string path, Stream content, long length, CancellationToken cancellation)
    {
        long written = 0;
        await using (FileStream target = new(path, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite }))
        {
            byte[] buffer = new byte[64 * 1024];
            int read;
            while ((read = await content.ReadAsync(buffer, cancellation)) > 0)
            {
                written += read;
                if (written > length)
                {
                    break;
                }

                await target.WriteAsync(buffer.AsMemory(0, read), cancellation);
            }
        }

        return written == length ? cancellation : throw new PortalException("The file did not arrive whole.");
    }

    private async Task Admit(string userId, bool admin, string otherId, long length, CancellationToken cancellation = default)
    {
        if (length <= 0)
        {
            throw new PortalException("That file is empty.");
        }

        if (length > await Largest(admin, cancellation))
        {
            throw new PortalException("That file is too large.");
        }

        await messages.CheckFiles(userId, otherId, cancellation);
        files.CheckRoom(length);
    }

    // Counted before the file arrives, so that uploads at the same time cannot pass a limit together.
    private async Task<long?> Reserve(string userId, bool admin, IPAddress? address, long length, CancellationToken cancellation = default)
    {
        await counting.WaitAsync(cancellation);
        try
        {
            string from = From(address);
            await Left(userId, admin, from, length, cancellation);
            return admin
                ? null
                : await database.Scalar<long>(
                    "INSERT INTO message_uploads(user_id, address, size, created) VALUES($user, $address, $size, $now) RETURNING id",
                    [("$user", userId), ("$address", from), ("$size", length), ("$now", time.GetUtcNow().ToUnixTimeSeconds())],
                    cancellation);
        }
        finally
        {
            counting.Release();
        }
    }

    // What more the limits let the sender upload, refusing a file that does not fit them.
    private async Task<long> Left(string userId, bool admin, string from, long length, CancellationToken cancellation = default)
    {
        if (await database.Scalar<long>("SELECT COUNT(*) FROM message_files WHERE user_id = $user AND message_id IS NULL", [("$user", userId)], cancellation) >= mostWaiting)
        {
            throw new PortalException("Too many files wait to be sent. Send or remove some first.");
        }

        if (admin)
        {
            return long.MaxValue;
        }

        long left = long.MaxValue;
        MessagingSettingsView limits = await policy.Settings(cancellation);
        foreach ((int days, int most, string period) in new[] { (1, limits.FileDayMegabytes, "day"), (7, limits.FileWeekMegabytes, "week") })
        {
            long since = time.GetUtcNow().AddDays(-days).ToUnixTimeSeconds();
            foreach ((string column, string value) in new[] { ("user_id", userId), ("address", from) })
            {
                long used = await database.Scalar<long>(
                    $"SELECT COALESCE(SUM(size), 0) FROM message_uploads WHERE {column} = $value AND created > $since",
                    [("$value", value), ("$since", since)],
                    cancellation);
                if (used + length > most * 1024L * 1024)
                {
                    throw new PortalException($"That is past the limit of {most} MB of files a {period}.");
                }

                left = Math.Min(left, (most * 1024L * 1024) - used);
            }
        }

        return left;
    }

    private string From(IPAddress? address)
        => address is null ? "unknown" : addresses.Hash(address);

    // A file's name is only ever shown and offered for saving.
    private string Name(string name)
    {
        string plain = new([.. name.Replace('\\', '/').Split('/')[^1].Where(letter => !char.IsControl(letter) && char.GetUnicodeCategory(letter) != UnicodeCategory.Format)]);
        plain = plain.Trim().TrimStart('.');
        if (plain.Length > 180)
        {
            string extension = System.IO.Path.GetExtension(plain) is { Length: <= 20 } found ? found : string.Empty;
            plain = plain[..(char.IsHighSurrogate(plain[179 - extension.Length]) ? 179 - extension.Length : 180 - extension.Length)] + extension;
        }

        return plain.Length > 0 ? plain : "file";
    }
}
