namespace Markwardt.Portal;

/// <summary>
/// The lasting list of deleted accounts: in the database, and as a copy in a folder of choice, such as beside the
/// backups, so that restoring one that is older than a deletion can delete again.
/// </summary>
internal interface IDeletionList
{
    /// <summary>Gets the name of the copy in its folder.</summary>
    string CopyName { get; }

    /// <summary>Lists every deletion, the oldest first.</summary>
    Task<IReadOnlyList<DeletionRecord>> All(CancellationToken cancellation = default);

    /// <summary>Lists those a module has yet to hear of.</summary>
    Task<IReadOnlyList<DeletionRecord>> Pending(string appId, CancellationToken cancellation = default);

    /// <summary>Notes that a module removed what it had of a deleted account.</summary>
    Task Done(string userId, string appId, CancellationToken cancellation = default);

    /// <summary>Has every module hear of every deletion again, as after its data was restored.</summary>
    Task Reopen(CancellationToken cancellation = default);

    /// <summary>Adds the deletions of another list, such as the copy beside a backup.</summary>
    Task Merge(IReadOnlyList<DeletionRecord> records, CancellationToken cancellation = default);

    /// <summary>Reads the copy in a folder, which is empty when there is none.</summary>
    Task<IReadOnlyList<DeletionRecord>> Read(string folder, CancellationToken cancellation = default);

    /// <summary>Keeps a copy in a folder from now on, or none.</summary>
    Task KeepCopy(string? folder, CancellationToken cancellation = default);

    /// <summary>Writes the copy anew, where one is kept.</summary>
    Task WriteCopy(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class DeletionList(IDatabase database, ISettingsStore settings, ILogger<DeletionList> logger) : IDeletionList
{
    private readonly string setting = "deletions.copy";

    private readonly SemaphoreSlim writing = new(1, 1);

    /// <inheritdoc />
    public string CopyName { get; } = "deleted-accounts.json";

    /// <inheritdoc />
    public Task<IReadOnlyList<DeletionRecord>> All(CancellationToken cancellation = default)
        => database.Query("SELECT user_id, with_content, deleted FROM deletions ORDER BY deleted, rowid", Read, cancellation: cancellation);

    /// <inheritdoc />
    public Task<IReadOnlyList<DeletionRecord>> Pending(string appId, CancellationToken cancellation = default)
        => database.Query(
            "SELECT d.user_id, d.with_content, d.deleted FROM deletions d WHERE NOT EXISTS (SELECT 1 FROM deletion_modules m WHERE m.user_id = d.user_id AND m.app_id = $app) ORDER BY d.deleted, d.rowid",
            Read,
            [("$app", appId)],
            cancellation);

    /// <inheritdoc />
    public async Task Done(string userId, string appId, CancellationToken cancellation = default)
        => await database.Execute("INSERT OR IGNORE INTO deletion_modules(user_id, app_id) VALUES($user, $app)", [("$user", userId), ("$app", appId)], cancellation);

    /// <inheritdoc />
    public async Task Reopen(CancellationToken cancellation = default)
        => await database.Execute("DELETE FROM deletion_modules", cancellation: cancellation);

    /// <inheritdoc />
    public async Task Merge(IReadOnlyList<DeletionRecord> records, CancellationToken cancellation = default)
    {
        foreach (DeletionRecord record in records)
        {
            await database.Execute(
                "INSERT INTO deletions(user_id, with_content, deleted) VALUES($user, $content, $deleted) ON CONFLICT(user_id) DO UPDATE SET with_content = MAX(with_content, excluded.with_content)",
                [("$user", record.UserId), ("$content", record.WithContent), ("$deleted", record.Deleted.ToUnixTimeSeconds())],
                cancellation);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DeletionRecord>> Read(string folder, CancellationToken cancellation = default)
    {
        string path = Path.Combine(folder, CopyName);
        return File.Exists(path)
            ? JsonSerializer.Deserialize<IReadOnlyList<DeletionRecord>>(await File.ReadAllTextAsync(path, cancellation), PortalProtocol.Json) ?? []
            : [];
    }

    /// <inheritdoc />
    public async Task KeepCopy(string? folder, CancellationToken cancellation = default)
    {
        await settings.Set(setting, folder, cancellation);
        await WriteCopy(cancellation);
    }

    /// <inheritdoc />
    public async Task WriteCopy(CancellationToken cancellation = default)
    {
        await writing.WaitAsync(cancellation);
        try
        {
            if (await settings.Get(setting, cancellation) is not { } folder || !Directory.Exists(folder))
            {
                return;
            }

            // What the copy already holds is kept: the database may have been put back to an earlier day.
            await Merge(await Read(folder, cancellation), cancellation);
            string path = Path.Combine(folder, CopyName);
            string temporary = $"{path}.new";
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(await All(cancellation), PortalProtocol.Json), cancellation);
            File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(temporary, path, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning("The copy of the deleted accounts could not be written: {Reason}", exception.Message);
        }
        finally
        {
            writing.Release();
        }
    }

    private DeletionRecord Read(SqliteDataReader row)
        => new() { UserId = row.GetString(0), WithContent = row.GetBoolean(1), Deleted = DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(2)) };
}
