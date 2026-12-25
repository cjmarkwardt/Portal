namespace Markwardt.Portal;

/// <summary>
/// The stored mail queue.
/// </summary>
internal interface IMailStore
{
    /// <summary>Queues a message.</summary>
    Task Add(OutgoingMail mail, CancellationToken cancellation = default);

    /// <summary>Lists queued messages whose time has come, the oldest first.</summary>
    Task<IReadOnlyList<MailEntry>> Due(int most, CancellationToken cancellation = default);

    /// <summary>Lists the newest messages.</summary>
    Task<IReadOnlyList<MailEntry>> Recent(int most, CancellationToken cancellation = default);

    /// <summary>Records the outcome of a try.</summary>
    Task Update(long id, string status, int attempts, TimeSpan delay, string? error, CancellationToken cancellation = default);

    /// <summary>Queues a message again.</summary>
    Task Retry(long id, CancellationToken cancellation = default);

    /// <summary>Removes finished messages older than the given age.</summary>
    Task Prune(TimeSpan age, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class MailStore(IDatabase database, TimeProvider time) : IMailStore
{
    private readonly string columns = "SELECT id, app_id, sender_name, sender_address, recipient, reply_to, subject, text, html, status, attempts, error, created FROM mail";

    /// <inheritdoc />
    public async Task Add(OutgoingMail mail, CancellationToken cancellation = default)
        => await database.Execute(
            "INSERT INTO mail(app_id, sender_name, sender_address, recipient, reply_to, subject, text, html, status, next_attempt, created) VALUES($app, $name, $address, $to, $reply, $subject, $text, $html, 'queued', $now, $now)",
            [("$app", mail.AppId), ("$name", mail.SenderName), ("$address", mail.SenderAddress), ("$to", mail.To), ("$reply", mail.ReplyTo), ("$subject", mail.Subject), ("$text", mail.Text), ("$html", mail.Html), ("$now", Now())],
            cancellation);

    /// <inheritdoc />
    public Task<IReadOnlyList<MailEntry>> Due(int most, CancellationToken cancellation = default)
        => database.Query($"{columns} WHERE status = 'queued' AND next_attempt <= $now ORDER BY next_attempt, id LIMIT $most", Read, [("$now", Now()), ("$most", most)], cancellation);

    /// <inheritdoc />
    public Task<IReadOnlyList<MailEntry>> Recent(int most, CancellationToken cancellation = default)
        => database.Query($"{columns} ORDER BY id DESC LIMIT $most", Read, [("$most", most)], cancellation);

    /// <inheritdoc />
    public async Task Update(long id, string status, int attempts, TimeSpan delay, string? error, CancellationToken cancellation = default)
        => await database.Execute(
            "UPDATE mail SET status = $status, attempts = $attempts, next_attempt = $next, error = $error WHERE id = $id",
            [("$id", id), ("$status", status), ("$attempts", attempts), ("$next", Now() + (long)delay.TotalSeconds), ("$error", error)],
            cancellation);

    /// <inheritdoc />
    public async Task Retry(long id, CancellationToken cancellation = default)
        => await database.Execute("UPDATE mail SET status = 'queued', attempts = 0, next_attempt = $now, error = NULL WHERE id = $id AND status <> 'sent'", [("$id", id), ("$now", Now())], cancellation);

    /// <inheritdoc />
    public async Task Prune(TimeSpan age, CancellationToken cancellation = default)
        => await database.Execute("DELETE FROM mail WHERE status <> 'queued' AND created < $before", [("$before", Now() - (long)age.TotalSeconds)], cancellation);

    private long Now()
        => time.GetUtcNow().ToUnixTimeSeconds();

    private MailEntry Read(SqliteDataReader row)
    {
        string? Text(int column) => row.IsDBNull(column) ? null : row.GetString(column);
        return new MailEntry
        {
            Id = row.GetInt64(0),
            Mail = new OutgoingMail { AppId = Text(1), SenderName = Text(2), SenderAddress = Text(3), To = row.GetString(4), ReplyTo = Text(5), Subject = row.GetString(6), Text = Text(7), Html = Text(8) },
            Status = row.GetString(9),
            Attempts = row.GetInt32(10),
            Error = Text(11),
            Created = DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(12)),
        };
    }
}
