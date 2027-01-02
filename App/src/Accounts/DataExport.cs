namespace Markwardt.Portal;

/// <summary>
/// Download My Data: a zip of what the portal and its modules hold about an account, what it wrote and attached, and
/// its messages.
/// </summary>
internal interface IDataExport
{
    /// <summary>
    /// Writes the zip as it is made. What the portal's records hold is collected first, so that what fails then does so
    /// before anything is written. What fails later leaves the zip without its end, so that nothing opens it as a
    /// whole one.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="begin">Gives what to write to, once everything is ready to be written.</param>
    /// <param name="cancellation">Cancels it.</param>
    /// <exception cref="PortalException">There is no such account, or one is being made for it already.</exception>
    Task Write(string userId, Func<Stream> begin, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class DataExport(
    IDatabase database,
    IUserStore users,
    IRoleStore roles,
    IPasskeyStore passkeys,
    IAvatarStore avatars,
    IMessageFiles files,
    IModuleCatalog catalog,
    IAccountHooks hooks,
    TimeProvider time) : IDataExport
{
    private readonly ConcurrentDictionary<string, bool> making = new();

    private readonly JsonSerializerOptions format = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <inheritdoc />
    public async Task Write(string userId, Func<Stream> begin, CancellationToken cancellation = default)
    {
        User user = await users.Find(userId, cancellation) ?? throw new PortalException("That user no longer exists.");
        if (!making.TryAdd(userId, true))
        {
            throw new PortalException("Your download is already being made.");
        }

        try
        {
            List<(string Name, byte[] Content)> records = [];
            IReadOnlyList<(string Name, string Path)> attached = await Collect(records, user, cancellation);

            // Not disposed when something fails, as that would end the zip like a whole one. It holds nothing else.
            Later target = new(begin());
            ZipArchive zip = await ZipArchive.CreateAsync(target, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancellation);
            foreach ((string name, byte[] content) in records)
            {
                await Entry(zip, name, new MemoryStream(content), cancellation);
            }

            foreach ((string name, string path) in attached)
            {
                // Its sender may have deleted one since.
                if (File.Exists(path))
                {
                    await using FileStream content = File.OpenRead(path);
                    await Entry(zip, name, content, cancellation);
                }
            }

            await Modules(zip, user.Id, cancellation);
            await zip.DisposeAsync();
            await target.FlushAsync(cancellation);
        }
        finally
        {
            making.TryRemove(userId, out _);
        }
    }

    // Adds what the portal's records hold, and returns the files that go with them.
    private async Task<IReadOnlyList<(string Name, string Path)>> Collect(List<(string Name, byte[] Content)> records, User user, CancellationToken cancellation)
    {
        IReadOnlyList<(string, object?)> own = [("$id", user.Id)];
        Json(
            records,
            "account.json",
            new
            {
                user.Id,
                user.Email,
                user.Name,
                Verified = user.IsVerified,
                Confirmed = user.IsConfirmed,
                Disabled = user.IsDisabled,
                Created = Time(await database.Scalar<long>("SELECT created FROM users WHERE id = $id", own, cancellation)),
                Roles = (await roles.Held(user.Id, cancellation)).Select(Named),
                Passkeys = (await passkeys.List(user.Id, cancellation)).Select(key => new { key.Name, Created = key.CreatedAt }),
                SignIns = await database.Query("SELECT renewed FROM sessions WHERE user_id = $id", row => new { LastRenewed = Time(row.GetInt64(0)) }, own, cancellation),
                PushBrowsers = await database.Query("SELECT endpoint, created, host FROM push_subscriptions WHERE user_id = $id", row => new { Endpoint = row.GetString(0), TurnedOn = Time(row.GetInt64(1)), At = row.GetString(2) }, own, cancellation),
                Uploads = await database.Query("SELECT size, created FROM message_uploads WHERE user_id = $id", row => new { Bytes = row.GetInt64(0), Time = Time(row.GetInt64(1)) }, own, cancellation),
                ModulesJoinedByInvite = await database.Query(
                    "SELECT i.app_id, m.joined FROM invite_members m JOIN invites i ON i.id = m.invite_id WHERE m.user_id = $id",
                    row => new { Module = row.IsDBNull(0) ? null : row.GetString(0), Joined = Time(row.GetInt64(1)) },
                    own,
                    cancellation),
            });
        if (await avatars.Find(user.Id, cancellation) is { } avatar)
        {
            records.Add(($"avatar.{avatar.Type.Split('/')[^1]}", avatar.Image.ToArray()));
        }

        Json(records, "contacts.json", await Others("message_contacts", own, cancellation));
        Json(records, "blocked.json", await Others("message_blocks", own, cancellation));
        IReadOnlyList<(string Name, string Path)> attached = await Messages(records, user.Id, cancellation);
        Json(
            records,
            "notices.json",
            await database.Query(
                "SELECT title, text, created, seen FROM notices WHERE user_id = $id ORDER BY id",
                row => new { Title = row.GetString(0), Text = row.GetString(1), Time = Time(row.GetInt64(2)), Read = row.GetBoolean(3) },
                own,
                cancellation));
        Json(
            records,
            "notice-preferences.json",
            await database.Query(
                "SELECT module, kind, is_on FROM notice_choices WHERE user_id = $id ORDER BY module, kind",
                row => new { Module = row.GetString(0), Kind = row.GetString(1), On = row.GetBoolean(2) },
                own,
                cancellation));
        Json(
            records,
            "reports.json",
            await database.Query(
                "SELECT text, sent, created FROM message_reports WHERE reporter_id = $id ORDER BY id",
                row => new { Message = row.GetString(0), Sent = Time(row.GetInt64(1)), Reported = Time(row.GetInt64(2)) },
                own,
                cancellation));

        // Without the text, whose links would let whoever reads the file in.
        Json(
            records,
            "mail.json",
            await database.Query(
                "SELECT recipient, subject, status, created FROM mail WHERE user_id = $id OR recipient COLLATE NOCASE = $email ORDER BY id",
                row => new { To = row.GetString(0), Subject = row.GetString(1), State = row.GetString(2), Time = Time(row.GetInt64(3)) },
                [("$id", user.Id), ("$email", user.Email)],
                cancellation));
        return attached;
    }

    private async Task<IReadOnlyList<(string Name, string Path)>> Messages(List<(string Name, byte[] Content)> records, string userId, CancellationToken cancellation)
    {
        IReadOnlyList<(string, object?)> own = [("$id", userId)];
        DateTimeOffset now = time.GetUtcNow();
        List<(long Message, string Id, string Name, long Size, bool There)> attached =
        [
            .. (await database.Query(
                "SELECT m.id, f.id, f.name, f.size, f.expires FROM message_files f JOIN messages m ON m.id = f.message_id WHERE m.sender_id = $id OR m.recipient_id = $id",
                row => (Message: row.GetInt64(0), Id: row.GetString(1), Name: row.GetString(2), Size: row.GetInt64(3), Expires: Time(row.GetInt64(4))),
                own,
                cancellation)).Select(file => (file.Message, file.Id, file.Name, file.Size, file.Expires > now && files.Has(file.Id))),
        ];
        ILookup<long, (long Message, string Id, string Name, long Size, bool There)> perMessage = attached.ToLookup(file => file.Message);
        Json(
            records,
            "messages.json",
            (await database.Query(
                """
                SELECT m.id, m.sender_id, m.recipient_id, u.name, m.text, m.created FROM messages m
                LEFT JOIN users u ON u.id = CASE WHEN m.sender_id = $id THEN m.recipient_id ELSE m.sender_id END
                WHERE m.sender_id = $id OR m.recipient_id = $id ORDER BY m.id
                """,
                row => (Id: row.GetInt64(0), Sent: row.GetString(1) == userId, Other: row.GetString(1) == userId ? row.GetString(2) : row.GetString(1), Name: row.IsDBNull(3) ? "Deleted User" : row.GetString(3), Text: row.GetString(4), Time: Time(row.GetInt64(5))),
                own,
                cancellation)).Select(message => new
                {
                    Direction = message.Sent ? "sent" : "received",
                    With = message.Name,
                    WithId = message.Other,
                    message.Text,
                    message.Time,
                    Files = perMessage[message.Id].Select(file => new { file.Name, Bytes = file.Size, Path = file.There ? $"files/{file.Id}/{file.Name}" : null }),
                }));
        return [.. attached.Where(file => file.There).Select(file => ($"files/{file.Id}/{file.Name}", files.Path(file.Id)))];
    }

    private async Task Modules(ZipArchive zip, string userId, CancellationToken cancellation)
    {
        await hooks.Export(
            userId,
            async (module, write) =>
            {
                await using ModuleExport export = new(zip, $"modules/{module}");
                await write(export);
            },
            cancellation);
    }

    private string Named(HeldRole role)
        => role.Module.Length == 0
            ? role == HeldRole.Admin ? "Admin" : "Verifier"
            : catalog.Find(role.Module) is { } module
                ? $"{module.Manifest.Name}: {module.Manifest.OfferedRoles.FirstOrDefault(offered => offered.Id == role.Id)?.Name ?? role.Id}"
                : $"{role.Module}: {role.Id}";

    private Task<IReadOnlyList<string>> Others(string table, IReadOnlyList<(string, object?)> own, CancellationToken cancellation)
        => database.Query($"SELECT u.name FROM {table} t JOIN users u ON u.id = t.other_id WHERE t.user_id = $id ORDER BY u.name_key", row => row.GetString(0), own, cancellation);

    private DateTimeOffset Time(long seconds)
        => DateTimeOffset.FromUnixTimeSeconds(seconds);

    private void Json(List<(string Name, byte[] Content)> records, string name, object value)
        => records.Add((name, JsonSerializer.SerializeToUtf8Bytes(value, format)));

    private async Task Entry(ZipArchive zip, string name, Stream content, CancellationToken cancellation)
    {
        await using Stream entry = await zip.CreateEntry(name, CompressionLevel.Fastest).OpenAsync(cancellation);
        await content.CopyToAsync(entry, cancellation);
    }

    // Even closed asynchronously, a file in a zip writes its last few bytes synchronously, which the server refuses. They
    // are held until the next write that is not, or the end.
    private sealed class Later(Stream target) : Stream
    {
        private readonly MemoryStream held = new();

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
            => held.Write(buffer, offset, count);

        public override void Write(ReadOnlySpan<byte> buffer)
            => held.Write(buffer);

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Send(cancellationToken);
            await target.WriteAsync(buffer, cancellationToken);
        }

        public override void Flush()
        {
        }

        public override async Task FlushAsync(CancellationToken cancellationToken)
        {
            await Send(cancellationToken);
            await target.FlushAsync(cancellationToken);
        }

        public override int Read(byte[] buffer, int offset, int count)
            => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin)
            => throw new NotSupportedException();

        public override void SetLength(long value)
            => throw new NotSupportedException();

        private async Task Send(CancellationToken cancellation)
        {
            if (held.Length > 0)
            {
                await target.WriteAsync(held.GetBuffer().AsMemory(0, (int)held.Length), cancellation);
                held.SetLength(0);
            }
        }
    }

    // A module's own folder in the zip, which it can write nothing outside of. A file it left open is closed with it.
    private sealed class ModuleExport(ZipArchive zip, string folder) : IPortalExport, IAsyncDisposable
    {
        private Stream? open;

        public async Task<Stream> Create(string path, CancellationToken cancellation = default)
        {
            string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts.Any(part => part is "." or ".." || part.Any(char.IsControl)))
            {
                throw new ArgumentException("That is not a path within the module's folder.", nameof(path));
            }

            await DisposeAsync();
            return open = await zip.CreateEntry($"{folder}/{string.Join('/', parts)}", CompressionLevel.Fastest).OpenAsync(cancellation);
        }

        public async ValueTask DisposeAsync()
        {
            if (open is not null)
            {
                await open.DisposeAsync();
                open = null;
            }
        }
    }
}
