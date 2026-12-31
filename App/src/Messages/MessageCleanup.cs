namespace Markwardt.Portal;

/// <summary>
/// Removes what of messages has had its time: expired and never sent files, counts, address hashes and reports.
/// </summary>
internal interface IMessageCleanup
{
    /// <summary>Removes it.</summary>
    Task Run(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class MessageCleanup(IDatabase database, IMessageFiles files, IReportService reports, IAccountGate gate, TimeProvider time) : IMessageCleanup
{
    private readonly TimeSpan abandoned = TimeSpan.FromDays(1);

    /// <inheritdoc />
    public async Task Run(CancellationToken cancellation = default)
    {
        DateTimeOffset now = time.GetUtcNow();
        using (await gate.Enter(cancellation))
        {
            IReadOnlyList<(string, object?)> unsent = [("$before", (now - abandoned).ToUnixTimeSeconds())];
            IReadOnlyList<string> gone = await database.Query("SELECT id FROM message_files WHERE message_id IS NULL AND created <= $before", row => row.GetString(0), unsent, cancellation);
            await database.Execute("DELETE FROM message_files WHERE message_id IS NULL AND created <= $before", unsent, cancellation);
            IReadOnlyList<string> expired = await database.Query("SELECT id FROM message_files WHERE expires <= $now", row => row.GetString(0), [("$now", now.ToUnixTimeSeconds())], cancellation);
            foreach (string id in gone.Concat(expired))
            {
                files.Delete(id);
            }
        }

        // An upload counts for a week and a stranger messaged for a day, and neither is kept longer.
        await database.Execute("DELETE FROM message_uploads WHERE created <= $before", [("$before", now.AddDays(-7).ToUnixTimeSeconds())], cancellation);
        await database.Execute("DELETE FROM message_strangers WHERE written <= $before", [("$before", now.AddDays(-1).ToUnixTimeSeconds())], cancellation);

        foreach (long id in await database.Query("SELECT id FROM message_reports WHERE created <= $before", row => row.GetInt64(0), [("$before", (now - reports.Lifetime).ToUnixTimeSeconds())], cancellation))
        {
            await reports.Settle(id, cancellation);
        }

        // Files whose row went without them, such as when the portal stopped in between. One being uploaded is new.
        foreach (string id in files.Stored(DateTimeOffset.UtcNow - abandoned))
        {
            if (await database.Scalar<long>("SELECT COUNT(*) FROM message_files WHERE id = $id", [("$id", id)], cancellation) == 0)
            {
                files.Delete(id);
            }
        }

        foreach (long report in files.StoredReports())
        {
            if (await database.Scalar<long>("SELECT COUNT(*) FROM message_reports WHERE id = $id", [("$id", report)], cancellation) == 0)
            {
                files.DeleteReport(report);
            }
        }
    }
}
