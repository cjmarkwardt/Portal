namespace Markwardt.Portal;

/// <summary>
/// The notices of accounts and which kinds each has turned on or off, as kept. Who is told of what is for
/// <see cref="INotices" /> to decide.
/// </summary>
internal interface INoticeStore
{
    /// <summary>Gets how many notices an account keeps.</summary>
    int Most { get; }

    /// <summary>Keeps a notice in place of the unread one of the same thing.</summary>
    /// <param name="notice">The notice.</param>
    /// <param name="isStanding">Whether nothing is added where the account was already told this of the thing, read or not.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Its identifier, or <see langword="null" /> when nothing was added.</returns>
    Task<long?> Add(StoredNotice notice, bool isStanding = false, CancellationToken cancellation = default);

    /// <summary>Lists the notices of an account, the newest first.</summary>
    Task<IReadOnlyList<StoredNotice>> List(string userId, CancellationToken cancellation = default);

    /// <summary>Counts the unread notices of an account.</summary>
    Task<int> Unread(string userId, CancellationToken cancellation = default);

    /// <summary>Marks one notice of an account as read.</summary>
    Task Read(string userId, long id, CancellationToken cancellation = default);

    /// <summary>Marks every notice of an account as read.</summary>
    Task ReadAll(string userId, CancellationToken cancellation = default);

    /// <summary>Marks the notices of an account about a module's things as read.</summary>
    Task Look(string userId, string module, IReadOnlyCollection<string> things, CancellationToken cancellation = default);

    /// <summary>Removes the notices of a module that match all that is given.</summary>
    /// <param name="module">The module, empty for the portal.</param>
    /// <param name="thing">What they are about.</param>
    /// <param name="scope">What they belong to.</param>
    /// <param name="userId">Whose they are.</param>
    /// <param name="kind">Of which kind.</param>
    /// <param name="cancellation">Cancels the request.</param>
    Task Withdraw(string module, string? thing = null, string? scope = null, string? userId = null, string? kind = null, CancellationToken cancellation = default);

    /// <summary>Lists what the notices of a kind are about.</summary>
    Task<IReadOnlyList<string>> Things(string module, string kind, CancellationToken cancellation = default);

    /// <summary>Tells whether an account turned a kind on or off, or <see langword="null" /> when it left it as it starts.</summary>
    Task<bool?> Choice(string userId, string module, string kind, CancellationToken cancellation = default);

    /// <summary>Keeps that an account turned a kind on or off.</summary>
    Task Choose(string userId, string module, string kind, bool isOn, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class NoticeStore(IDatabase database, TimeProvider time) : INoticeStore
{
    private readonly string columns = "SELECT id, user_id, module, kind, thing, scope, title, text, path, names, created, seen FROM notices";

    // So that two tellings of one thing at once do not leave two unread.
    private readonly SemaphoreSlim adding = new(1, 1);

    /// <inheritdoc />
    public int Most => 100;

    /// <inheritdoc />
    public async Task<long?> Add(StoredNotice notice, bool isStanding = false, CancellationToken cancellation = default)
    {
        IReadOnlyList<(string, object?)> values =
        [
            ("$user", notice.UserId), ("$module", notice.Module), ("$kind", notice.Kind), ("$thing", notice.Thing), ("$scope", notice.Scope),
            ("$title", notice.Title), ("$text", notice.Text), ("$path", notice.Path), ("$names", string.Join(' ', notice.Names)), ("$now", time.GetUtcNow().ToUnixTimeSeconds()), ("$most", Most),
        ];
        await adding.WaitAsync(cancellation);
        try
        {
            if (isStanding && await database.Scalar<long>("SELECT COUNT(*) FROM notices WHERE user_id = $user AND module = $module AND thing = $thing AND text = $text", values, cancellation) > 0)
            {
                return null;
            }

            await database.Execute("DELETE FROM notices WHERE user_id = $user AND module = $module AND thing = $thing AND seen = 0", values, cancellation);
            long id = await database.Scalar<long>(
                "INSERT INTO notices(user_id, module, kind, thing, scope, title, text, path, names, created) VALUES($user, $module, $kind, $thing, $scope, $title, $text, $path, $names, $now) RETURNING id",
                values,
                cancellation);
            await database.Execute("DELETE FROM notices WHERE user_id = $user AND id NOT IN (SELECT id FROM notices WHERE user_id = $user ORDER BY id DESC LIMIT $most)", values, cancellation);
            return id;
        }
        finally
        {
            adding.Release();
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<StoredNotice>> List(string userId, CancellationToken cancellation = default)
        => database.Query(
            $"{columns} WHERE user_id = $user ORDER BY id DESC",
            row => new StoredNotice
            {
                Id = row.GetInt64(0),
                UserId = row.GetString(1),
                Module = row.GetString(2),
                Kind = row.GetString(3),
                Thing = row.GetString(4),
                Scope = row.GetString(5),
                Title = row.GetString(6),
                Text = row.GetString(7),
                Path = row.GetString(8),
                Names = row.GetString(9).Split(' ', StringSplitOptions.RemoveEmptyEntries),
                Time = DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(10)),
                IsRead = row.GetBoolean(11),
            },
            [("$user", userId)],
            cancellation);

    /// <inheritdoc />
    public async Task<int> Unread(string userId, CancellationToken cancellation = default)
        => (int)await database.Scalar<long>("SELECT COUNT(*) FROM notices WHERE user_id = $user AND seen = 0", [("$user", userId)], cancellation);

    /// <inheritdoc />
    public async Task Read(string userId, long id, CancellationToken cancellation = default)
        => await database.Execute("UPDATE notices SET seen = 1 WHERE user_id = $user AND id = $id", [("$user", userId), ("$id", id)], cancellation);

    /// <inheritdoc />
    public async Task ReadAll(string userId, CancellationToken cancellation = default)
        => await database.Execute("UPDATE notices SET seen = 1 WHERE user_id = $user AND seen = 0", [("$user", userId)], cancellation);

    /// <inheritdoc />
    public async Task Look(string userId, string module, IReadOnlyCollection<string> things, CancellationToken cancellation = default)
    {
        foreach (string thing in things)
        {
            await database.Execute(
                "UPDATE notices SET seen = 1 WHERE user_id = $user AND module = $module AND thing = $thing AND seen = 0",
                [("$user", userId), ("$module", module), ("$thing", thing)],
                cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Withdraw(string module, string? thing = null, string? scope = null, string? userId = null, string? kind = null, CancellationToken cancellation = default)
        => await database.Execute(
            """
            DELETE FROM notices WHERE module = $module AND ($thing IS NULL OR thing = $thing) AND ($scope IS NULL OR scope = $scope)
                AND ($user IS NULL OR user_id = $user) AND ($kind IS NULL OR kind = $kind)
            """,
            [("$module", module), ("$thing", thing), ("$scope", scope), ("$user", userId), ("$kind", kind)],
            cancellation);

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> Things(string module, string kind, CancellationToken cancellation = default)
        => database.Query("SELECT DISTINCT thing FROM notices WHERE module = $module AND kind = $kind", row => row.GetString(0), [("$module", module), ("$kind", kind)], cancellation);

    /// <inheritdoc />
    public async Task<bool?> Choice(string userId, string module, string kind, CancellationToken cancellation = default)
        => (await database.Query(
            "SELECT is_on FROM notice_choices WHERE user_id = $user AND module = $module AND kind = $kind",
            row => (bool?)row.GetBoolean(0),
            [("$user", userId), ("$module", module), ("$kind", kind)],
            cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task Choose(string userId, string module, string kind, bool isOn, CancellationToken cancellation = default)
        => await database.Execute(
            "INSERT OR REPLACE INTO notice_choices(user_id, module, kind, is_on) VALUES($user, $module, $kind, $on)",
            [("$user", userId), ("$module", module), ("$kind", kind), ("$on", isOn)],
            cancellation);
}
