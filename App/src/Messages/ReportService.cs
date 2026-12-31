namespace Markwardt.Portal;

/// <summary>
/// Reported messages: a copy of what was reported, kept for administrators until one settles it, and no longer than
/// 30 days, whatever becomes of the message or its sender.
/// </summary>
internal interface IReportService
{
    /// <summary>Gets how long a report's copy is kept.</summary>
    TimeSpan Lifetime { get; }

    /// <summary>Reports a message the account received, and returns the report.</summary>
    /// <exception cref="PortalException">The account did not receive it, or reported it already.</exception>
    Task<long> Report(string userId, long messageId, CancellationToken cancellation = default);

    /// <summary>Lists the reports to settle, the newest first.</summary>
    Task<IReadOnlyList<ReportRow>> List(CancellationToken cancellation = default);

    /// <summary>Counts the reports to settle.</summary>
    Task<int> Count(CancellationToken cancellation = default);

    /// <summary>Removes a report and its copy.</summary>
    Task Settle(long id, CancellationToken cancellation = default);

    /// <summary>Gets the path and name of a file a report keeps.</summary>
    /// <exception cref="PortalException">There is none.</exception>
    Task<(string Path, string Name)> File(long report, string id, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ReportService(IDatabase database, IUserStore users, IMessageFiles files, IAccountGate gate, INoticeStore notices, TimeProvider time) : IReportService
{
    private readonly int mostOpen = 50;

    /// <inheritdoc />
    public TimeSpan Lifetime { get; } = TimeSpan.FromDays(30);

    /// <inheritdoc />
    public async Task<long> Report(string userId, long messageId, CancellationToken cancellation = default)
    {
        using IDisposable pass = await gate.Enter(cancellation);
        (string Sender, string Text, long Created) message = (await database.Query(
            "SELECT sender_id, text, created FROM messages WHERE id = $id AND recipient_id = $user",
            row => (row.GetString(0), row.GetString(1), row.GetInt64(2)),
            [("$id", messageId), ("$user", userId)],
            cancellation)).FirstOrDefault();
        if (message.Sender is null)
        {
            throw new PortalException("Only a message you received can be reported.");
        }

        if (await database.Scalar<long>("SELECT COUNT(*) FROM message_reports WHERE message_id = $id AND reporter_id = $user", [("$id", messageId), ("$user", userId)], cancellation) > 0)
        {
            throw new PortalException("You reported that already.");
        }

        if (await database.Scalar<long>("SELECT COUNT(*) FROM message_reports WHERE reporter_id = $user", [("$user", userId)], cancellation) >= mostOpen)
        {
            throw new PortalException("Too many of your reports wait. Try again later.");
        }

        long report = await database.Scalar<long>(
            "INSERT INTO message_reports(message_id, sender_id, reporter_id, text, sent, created) VALUES($message, $sender, $user, $text, $sent, $now) RETURNING id",
            [("$message", messageId), ("$sender", message.Sender), ("$user", userId), ("$text", message.Text), ("$sent", message.Created), ("$now", time.GetUtcNow().ToUnixTimeSeconds())],
            cancellation);
        foreach ((string id, string name, long size) in await database.Query(
            "SELECT id, name, size FROM message_files WHERE message_id = $id",
            row => (row.GetString(0), row.GetString(1), row.GetInt64(2)),
            [("$id", messageId)],
            cancellation))
        {
            if (files.Has(id))
            {
                System.IO.File.Copy(files.Path(id), files.ReportPath(report, id), true);
            }

            await database.Execute("INSERT INTO message_report_files(report_id, id, name, size) VALUES($report, $id, $name, $size)", [("$report", report), ("$id", id), ("$name", name), ("$size", size)], cancellation);
        }

        return report;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ReportRow>> List(CancellationToken cancellation = default)
    {
        IReadOnlyList<(long Id, string Sender, string Reporter, string Text, long Sent, long Created)> found = await database.Query(
            "SELECT id, sender_id, reporter_id, text, sent, created FROM message_reports WHERE created > $since ORDER BY id DESC",
            row => (row.GetInt64(0), row.GetString(1), row.GetString(2), row.GetString(3), row.GetInt64(4), row.GetInt64(5)),
            [("$since", Since())],
            cancellation);
        List<ReportRow> rows = [];
        foreach ((long id, string senderId, string reporterId, string text, long sent, long created) in found)
        {
            User? sender = await users.Find(senderId, cancellation);
            User? reporter = await users.Find(reporterId, cancellation);
            rows.Add(new ReportRow
            {
                Id = id,
                SenderId = sender is null ? null : senderId,
                Sender = sender?.Name ?? "Deleted User",
                SenderDisabled = sender?.IsDisabled == true,
                Reporter = reporter?.Name ?? "Deleted User",
                ReporterId = reporter is null ? null : reporterId,
                Text = text,
                Sent = DateTimeOffset.FromUnixTimeSeconds(sent),
                Reported = DateTimeOffset.FromUnixTimeSeconds(created),
                Files = await database.Query(
                    "SELECT id, name, size FROM message_report_files WHERE report_id = $report",
                    row =>
                    {
                        string file = row.GetString(0);
                        return new MessageFileRow { Id = file, Name = row.GetString(1), Size = row.GetInt64(2), Expired = !files.HasReport(id, file) };
                    },
                    [("$report", id)],
                    cancellation),
            });
        }

        return rows;
    }

    /// <inheritdoc />
    public async Task<int> Count(CancellationToken cancellation = default)
        => (int)await database.Scalar<long>("SELECT COUNT(*) FROM message_reports WHERE created > $since", [("$since", Since())], cancellation);

    /// <inheritdoc />
    public async Task Settle(long id, CancellationToken cancellation = default)
    {
        await database.Execute("DELETE FROM message_reports WHERE id = $id", [("$id", id)], cancellation);
        files.DeleteReport(id);
        await notices.Withdraw(NoticeKinds.Portal, $"report:{id}", cancellation: cancellation);
    }

    /// <inheritdoc />
    public async Task<(string Path, string Name)> File(long report, string id, CancellationToken cancellation = default)
    {
        string? name = await database.Scalar<string>(
            "SELECT f.name FROM message_report_files f JOIN message_reports r ON r.id = f.report_id WHERE r.id = $report AND f.id = $id AND r.created > $since",
            [("$report", report), ("$id", id), ("$since", Since())],
            cancellation);
        return name is not null && files.HasReport(report, id)
            ? (files.ReportPath(report, id), name)
            : throw new PortalException("There is no such file.");
    }

    private long Since()
        => (time.GetUtcNow() - Lifetime).ToUnixTimeSeconds();
}
