namespace Markwardt.Portal;

/// <summary>
/// Download My Data: a zip of what the portal and its modules hold about an account, what it wrote and attached, and
/// its messages.
/// </summary>
internal interface IDataExport
{
    /// <summary>Makes the zip, which is gone once the stream is closed.</summary>
    /// <exception cref="PortalException">One is being made for the account already.</exception>
    Task<Stream> Build(string userId, CancellationToken cancellation = default);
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
    PortalConfig config,
    TimeProvider time) : IDataExport
{
    private readonly ConcurrentDictionary<string, bool> making = new();

    private readonly JsonSerializerOptions format = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <inheritdoc />
    public async Task<Stream> Build(string userId, CancellationToken cancellation = default)
    {
        User user = await users.Find(userId, cancellation) ?? throw new PortalException("That user no longer exists.");
        if (!making.TryAdd(userId, true))
        {
            throw new PortalException("Your download is already being made.");
        }

        try
        {
            string folder = Path.Combine(config.DataFolder, "exports");
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            string path = Path.Combine(folder, Secrets.New());
            FileStream stream = new(path, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite });
            try
            {
                // Unnamed at once, so that nothing is left of it however this ends.
                File.Delete(path);
                using (ZipArchive zip = new(stream, ZipArchiveMode.Create, leaveOpen: true))
                {
                    await Write(zip, user, cancellation);
                }

                stream.Position = 0;
                return stream;
            }
            catch
            {
                await stream.DisposeAsync();
                throw;
            }
        }
        finally
        {
            making.TryRemove(userId, out _);
        }
    }

    private async Task Write(ZipArchive zip, User user, CancellationToken cancellation)
    {
        IReadOnlyList<(string, object?)> own = [("$id", user.Id)];
        await Json(
            zip,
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
            },
            cancellation);
        if (await avatars.Find(user.Id, cancellation) is { } avatar)
        {
            await Entry(zip, $"avatar.{avatar.Type.Split('/')[^1]}", new MemoryStream(avatar.Image.ToArray()), cancellation);
        }

        await Json(zip, "contacts.json", await Others("message_contacts", own, cancellation), cancellation);
        await Json(zip, "blocked.json", await Others("message_blocks", own, cancellation), cancellation);
        await Messages(zip, user.Id, cancellation);
        await Json(
            zip,
            "notices.json",
            await database.Query(
                "SELECT title, text, created, seen FROM notices WHERE user_id = $id ORDER BY id",
                row => new { Title = row.GetString(0), Text = row.GetString(1), Time = Time(row.GetInt64(2)), Read = row.GetBoolean(3) },
                own,
                cancellation),
            cancellation);
        await Json(
            zip,
            "notice-preferences.json",
            await database.Query(
                "SELECT module, kind, is_on FROM notice_choices WHERE user_id = $id ORDER BY module, kind",
                row => new { Module = row.GetString(0), Kind = row.GetString(1), On = row.GetBoolean(2) },
                own,
                cancellation),
            cancellation);
        await Json(
            zip,
            "reports.json",
            await database.Query(
                "SELECT text, sent, created FROM message_reports WHERE reporter_id = $id ORDER BY id",
                row => new { Message = row.GetString(0), Sent = Time(row.GetInt64(1)), Reported = Time(row.GetInt64(2)) },
                own,
                cancellation),
            cancellation);

        // Without the text, whose links would let whoever reads the file in.
        await Json(
            zip,
            "mail.json",
            await database.Query(
                "SELECT recipient, subject, status, created FROM mail WHERE user_id = $id OR recipient COLLATE NOCASE = $email ORDER BY id",
                row => new { To = row.GetString(0), Subject = row.GetString(1), State = row.GetString(2), Time = Time(row.GetInt64(3)) },
                [("$id", user.Id), ("$email", user.Email)],
                cancellation),
            cancellation);
        await Modules(zip, user.Id, cancellation);
    }

    private async Task Messages(ZipArchive zip, string userId, CancellationToken cancellation)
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
        await Json(
            zip,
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
                }),
            cancellation);
        foreach ((long _, string id, string name, long _, bool there) in attached)
        {
            if (there)
            {
                await using FileStream content = File.OpenRead(files.Path(id));
                await Entry(zip, $"files/{id}/{name}", content, cancellation);
            }
        }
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

    private async Task Json(ZipArchive zip, string name, object value, CancellationToken cancellation)
        => await Entry(zip, name, new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(value, format)), cancellation);

    private async Task Entry(ZipArchive zip, string name, Stream content, CancellationToken cancellation)
    {
        await using Stream entry = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
        await content.CopyToAsync(entry, cancellation);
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
            return open = zip.CreateEntry($"{folder}/{string.Join('/', parts)}", CompressionLevel.Fastest).Open();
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
