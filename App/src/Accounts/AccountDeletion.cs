namespace Markwardt.Portal;

/// <summary>
/// Removes what belongs to a deleted account, and, when asked, what it wrote, in the portal and in its modules.
/// </summary>
internal interface IAccountDeletion
{
    /// <summary>Gets what deleting an account would leave behind, as sentences to show before.</summary>
    Task<IReadOnlyList<string>> Warnings(string userId, CancellationToken cancellation = default);

    /// <summary>
    /// Removes what the portal holds of an account and lists the deletion. The caller has checked that it may, and
    /// holds the <see cref="IAccountGate" />.
    /// </summary>
    Task Erase(string userId, bool withContent, CancellationToken cancellation = default);

    /// <summary>Has the modules remove theirs, and writes the copy of the list.</summary>
    Task Tell(CancellationToken cancellation = default);

    /// <summary>
    /// Deletes every listed account again, as after a backup was restored. To take in the list beside the backups,
    /// <see cref="IDeletionList.Merge" /> it first.
    /// </summary>
    Task Replay(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AccountDeletion(
    IUserStore users,
    IDatabase database,
    IDeletionList list,
    IMessageFiles files,
    IMessageCleanup cleanup,
    IAccountHooks hooks,
    IAccountGate gate,
    TimeProvider time) : IAccountDeletion
{
    // What it wrote when that goes too, and whatever neither side is left to see.
    private readonly string doomed = """
        SELECT id FROM messages WHERE (sender_id = $id AND ($content = 1 OR recipient_id NOT IN (SELECT id FROM users)))
            OR (recipient_id = $id AND sender_id NOT IN (SELECT id FROM users))
        """;

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> Warnings(string userId, CancellationToken cancellation = default)
        => hooks.DeletionWarnings(userId, cancellation);

    /// <inheritdoc />
    public async Task Erase(string userId, bool withContent, CancellationToken cancellation = default)
    {
        IReadOnlyList<(string, object?)> account = [("$id", userId), ("$content", withContent), ("$now", time.GetUtcNow().ToUnixTimeSeconds())];
        IReadOnlyList<string> removed = await database.Query(
            $"SELECT id FROM message_files WHERE (message_id IS NULL AND user_id = $id) OR message_id IN ({doomed})",
            row => row.GetString(0),
            account,
            cancellation);

        // In one with the account itself, so that a deletion is either listed and done or neither.
        await users.Delete(
            userId,
            [
                ("INSERT INTO deletions(user_id, with_content, deleted) VALUES($id, $content, $now) ON CONFLICT(user_id) DO UPDATE SET with_content = MAX(with_content, excluded.with_content)", account),
                ($"DELETE FROM message_files WHERE (message_id IS NULL AND user_id = $id) OR message_id IN ({doomed})", account),
                ($"DELETE FROM messages WHERE id IN ({doomed})", account),
                ("DELETE FROM codes WHERE user_id = $id", account),
            ],
            cancellation);
        foreach (string file in removed)
        {
            files.Delete(file);
        }
    }

    /// <inheritdoc />
    public async Task Tell(CancellationToken cancellation = default)
    {
        await list.WriteCopy(cancellation);
        await hooks.CatchUp(cancellation);
    }

    /// <inheritdoc />
    public async Task Replay(CancellationToken cancellation = default)
    {
        foreach (DeletionRecord record in await list.All(cancellation))
        {
            using (await gate.Enter(cancellation))
            {
                await Erase(record.UserId, record.WithContent, cancellation);
            }
        }

        await cleanup.Run(cancellation);
        await list.Reopen(cancellation);
        await Tell(cancellation);
    }
}
