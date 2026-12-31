namespace Markwardt.Portal;

/// <summary>
/// Messages between accounts, the contacts and blocks that go with them, and the rules of who may send what to whom.
/// </summary>
internal interface IMessageService
{
    /// <summary>Gets the conversations, contacts and blocked accounts of an account.</summary>
    Task<MessagesView> Overview(string userId, CancellationToken cancellation = default);

    /// <summary>
    /// Finds accounts to write to by their display names, contacts first. Unconfirmed, disabled and blocked accounts
    /// are left out.
    /// </summary>
    Task<IReadOnlyList<MessagePerson>> People(string userId, string query, CancellationToken cancellation = default);

    /// <summary>Gets the messages between an account and another, the newest ones before a message.</summary>
    /// <exception cref="PortalException">There is no such conversation.</exception>
    Task<ConversationView> Conversation(string userId, bool admin, string otherId, long? before = null, CancellationToken cancellation = default);

    /// <summary>Sends a message with files the sender uploaded before.</summary>
    /// <exception cref="PortalException">It may not be sent.</exception>
    Task Send(string userId, bool admin, string otherId, string text, IReadOnlyList<string> attachments, CancellationToken cancellation = default);

    /// <summary>Marks what another sent as read.</summary>
    Task MarkRead(string userId, string otherId, CancellationToken cancellation = default);

    /// <summary>Deletes a message its sender takes back, for both sides, with its files.</summary>
    /// <exception cref="PortalException">The account did not send it.</exception>
    Task Delete(string userId, long messageId, CancellationToken cancellation = default);

    /// <summary>Saves another account as a contact, or removes it.</summary>
    Task SetContact(string userId, string otherId, bool saved, CancellationToken cancellation = default);

    /// <summary>Blocks another account from sending messages, or lets it again.</summary>
    Task SetBlocked(string userId, string otherId, bool blocked, CancellationToken cancellation = default);

    /// <summary>Counts the unread messages of an account.</summary>
    Task<int> Unread(string userId, CancellationToken cancellation = default);

    /// <summary>Checks that an account may send files to another now.</summary>
    /// <exception cref="PortalException">It may not.</exception>
    Task CheckFiles(string userId, string otherId, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class MessageService(IDatabase database, IUserStore users, IMessagePolicy policy, IMessageFiles files, IPushService push, IScreens screens, IAccountGate gate, PortalConfig config, TimeProvider time) : IMessageService
{
    private readonly int longest = 8000;

    private readonly int mostFiles = 10;

    private readonly int page = 100;

    private readonly TimeSpan day = TimeSpan.FromDays(1);

    private readonly TimeSpan kept = TimeSpan.FromDays(7);

    // One answer whether an account is gone, disabled, unconfirmed or has blocked the sender.
    private readonly string unreachable = "That account cannot be messaged.";

    /// <inheritdoc />
    public async Task<MessagesView> Overview(string userId, CancellationToken cancellation = default)
    {
        IReadOnlyList<(string Other, long Last, int Unread)> threads = await database.Query(
            """
            SELECT other, MAX(id), SUM(unread) FROM (
                SELECT CASE WHEN sender_id = $me THEN recipient_id ELSE sender_id END AS other, id,
                    CASE WHEN recipient_id = $me AND seen = 0 THEN 1 ELSE 0 END AS unread
                FROM messages WHERE sender_id = $me OR recipient_id = $me)
            GROUP BY other ORDER BY MAX(id) DESC LIMIT 200
            """,
            row => (row.GetString(0), row.GetInt64(1), row.GetInt32(2)),
            [("$me", userId)],
            cancellation);
        HashSet<string> contacts = await Set("message_contacts", userId, cancellation);
        List<ConversationRow> conversations = [];
        foreach ((string other, long last, int unread) in threads)
        {
            (string text, long created, int attached) = (await database.Query(
                "SELECT text, created, (SELECT COUNT(*) FROM message_files f WHERE f.message_id = m.id) FROM messages m WHERE id = $id",
                row => (row.GetString(0), row.GetInt64(1), row.GetInt32(2)),
                [("$id", last)],
                cancellation)).FirstOrDefault();
            conversations.Add(new ConversationRow
            {
                Person = Describe(await users.Find(other, cancellation), other, contacts),
                Text = text.Length > 0 ? Shorten(text) : attached == 1 ? "1 File" : $"{attached} Files",
                Time = DateTimeOffset.FromUnixTimeSeconds(created),
                Unread = unread,
            });
        }

        return new MessagesView
        {
            Conversations = conversations,
            Contacts = await Listed("message_contacts", userId, contacts, cancellation),
            Blocked = await Listed("message_blocks", userId, contacts, cancellation),
        };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MessagePerson>> People(string userId, string query, CancellationToken cancellation = default)
    {
        string wanted = query.Trim().Length is > 0 and <= 80 ? Key(query) : string.Empty;
        HashSet<string> contacts = await Set("message_contacts", userId, cancellation);
        return await database.Query(
            """
            SELECT u.id, u.name, u.verified, a.version, c.other_id FROM users u
            LEFT JOIN avatars a ON a.user_id = u.id
            LEFT JOIN message_contacts c ON c.user_id = $me AND c.other_id = u.id
            WHERE u.id <> $me AND u.signup = 0 AND u.disabled = 0 AND u.password IS NOT NULL AND u.name_key <> ''
                AND ($query = '' OR instr(u.name_key, $query) > 0)
                AND NOT EXISTS (SELECT 1 FROM message_blocks b WHERE b.user_id = $me AND b.other_id = u.id)
            ORDER BY c.other_id IS NULL, u.name_key LIMIT 50
            """,
            row => new MessagePerson
            {
                Id = row.GetString(0),
                Name = row.GetString(1),
                IsVerified = row.GetBoolean(2),
                Avatar = row.IsDBNull(3) ? null : row.GetString(3),
                IsContact = !row.IsDBNull(4),
            },
            [("$me", userId), ("$query", wanted)],
            cancellation);
    }

    /// <inheritdoc />
    public async Task<ConversationView> Conversation(string userId, bool admin, string otherId, long? before = null, CancellationToken cancellation = default)
    {
        User? other = await users.Find(otherId, cancellation);
        bool had = await Has("SELECT 1 FROM messages WHERE (sender_id = $me AND recipient_id = $other) OR (sender_id = $other AND recipient_id = $me)", userId, otherId, cancellation);
        if (otherId == userId || (!had && other is not { IsUnconfirmed: false, IsDisabled: false, PasswordHash: not null }))
        {
            throw new PortalException("There is no such conversation.");
        }

        List<MessageRow> found =
        [
            .. await database.Query(
                """
                SELECT m.id, m.sender_id, m.text, m.created, r.id FROM messages m
                LEFT JOIN message_reports r ON r.message_id = m.id AND r.reporter_id = $me
                WHERE ((m.sender_id = $me AND m.recipient_id = $other) OR (m.sender_id = $other AND m.recipient_id = $me)) AND m.id < $before
                ORDER BY m.id DESC LIMIT $most
                """,
                row => new MessageRow
                {
                    Id = row.GetInt64(0),
                    Mine = row.GetString(1) == userId,
                    Text = row.GetString(2),
                    Time = DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(3)),
                    Reported = !row.IsDBNull(4),
                },
                [("$me", userId), ("$other", otherId), ("$before", before ?? long.MaxValue), ("$most", page + 1)],
                cancellation),
        ];
        bool earlier = found.Count > page;
        if (earlier)
        {
            found.RemoveAt(found.Count - 1);
        }

        found.Reverse();
        for (int index = 0; index < found.Count; index++)
        {
            found[index] = found[index] with { Files = await Attached(found[index].Id, cancellation) };
        }

        bool blocked = await Has("SELECT 1 FROM message_blocks WHERE user_id = $me AND other_id = $other", userId, otherId, cancellation);
        bool reachable = !blocked && await IsReachable(userId, other, cancellation);
        MessagingSettingsView limits = await policy.Settings(cancellation);
        return new ConversationView
        {
            Person = Describe(other, otherId, await Set("message_contacts", userId, cancellation)),
            Messages = found,
            Earlier = earlier,
            IsBlocked = blocked,
            CanSend = reachable,
            CanAttach = reachable && await Accepts(userId, otherId, cancellation),
            FileLimit = admin ? 0 : limits.FileMegabytes * 1024L * 1024,
        };
    }

    /// <inheritdoc />
    public async Task Send(string userId, bool admin, string otherId, string text, IReadOnlyList<string> attachments, CancellationToken cancellation = default)
    {
        string body = text.ReplaceLineEndings("\n").Trim();
        List<string> attached = [.. attachments.Distinct()];
        if (body.Length > longest)
        {
            throw new PortalException($"A message is at most {longest} characters.");
        }

        if (body.Length == 0 && attached.Count == 0)
        {
            throw new PortalException("Write something first.");
        }

        if (attached.Count > mostFiles)
        {
            throw new PortalException($"A message has at most {mostFiles} files.");
        }

        using (await gate.Enter(cancellation))
        {
            User? other = await users.Find(otherId, cancellation);
            if (await Has("SELECT 1 FROM message_blocks WHERE user_id = $me AND other_id = $other", userId, otherId, cancellation))
            {
                throw new PortalException("Unblock the account first.");
            }

            if (await users.Find(userId, cancellation) is not { IsActive: true } || !await IsReachable(userId, other, cancellation))
            {
                throw new PortalException(unreachable);
            }

            bool accepts = await Accepts(userId, otherId, cancellation);
            if (attached.Count > 0 && !accepts)
            {
                throw new PortalException("Files can be sent once they write back or save you as a contact.");
            }

            long now = time.GetUtcNow().ToUnixTimeSeconds();
            List<(string, IReadOnlyList<(string, object?)>)> statements =
            [
                ("INSERT INTO messages(sender_id, recipient_id, text, created) VALUES($me, $other, $text, $now)", [("$me", userId), ("$other", otherId), ("$text", body), ("$now", now)]),
            ];
            foreach (string file in attached)
            {
                long ready = await database.Scalar<long>("SELECT COUNT(*) FROM message_files WHERE id = $id AND user_id = $me AND message_id IS NULL", [("$id", file), ("$me", userId)], cancellation);
                if (ready == 0 || !files.Has(file))
                {
                    throw new PortalException("An attached file is no longer there. Attach it again.");
                }

                statements.Add((
                    "UPDATE message_files SET message_id = (SELECT MAX(id) FROM messages WHERE sender_id = $me), expires = $expires WHERE id = $id AND user_id = $me AND message_id IS NULL",
                    [("$me", userId), ("$id", file), ("$expires", now + (long)kept.TotalSeconds)]));
            }

            if (!accepts)
            {
                await CountStranger(userId, admin, otherId, cancellation);
                statements.Add(("INSERT OR REPLACE INTO message_strangers(user_id, other_id, written) VALUES($me, $other, $now)", [("$me", userId), ("$other", otherId), ("$now", now)]));
            }

            statements.Add(("INSERT OR IGNORE INTO message_written(user_id, other_id) VALUES($me, $other)", [("$me", userId), ("$other", otherId)]));
            await database.Batch(statements, cancellation);
        }

        // Nothing sounds for a conversation the recipient is reading.
        if (!screens.IsShown(otherId, NoticeKinds.Portal, $"message:{userId}"))
        {
            // Who wrote, not what: the text stays between the two.
            push.Queue(new()
            {
                UserId = otherId,
                Title = (await users.Find(userId, cancellation))?.Name is { Length: > 0 } name ? name : "Portal",
                Body = "New Message",
                Url = $"{config.PortalUrl}/?dialog=messages&to={Uri.EscapeDataString(userId)}",
                Tag = $"message:{userId}",
            });
        }
    }

    /// <inheritdoc />
    public async Task MarkRead(string userId, string otherId, CancellationToken cancellation = default)
        => await database.Execute("UPDATE messages SET seen = 1 WHERE recipient_id = $me AND sender_id = $other AND seen = 0", [("$me", userId), ("$other", otherId)], cancellation);

    /// <inheritdoc />
    public async Task Delete(string userId, long messageId, CancellationToken cancellation = default)
    {
        using (await gate.Enter(cancellation))
        {
            if (await database.Scalar<long>("SELECT COUNT(*) FROM messages WHERE id = $id AND sender_id = $me", [("$id", messageId), ("$me", userId)], cancellation) == 0)
            {
                throw new PortalException("Only the sender can delete a message.");
            }

            IReadOnlyList<string> attached = await database.Query("SELECT id FROM message_files WHERE message_id = $id", row => row.GetString(0), [("$id", messageId)], cancellation);
            await database.Batch(
                [
                    ("DELETE FROM message_files WHERE message_id = $id", [("$id", messageId)]),
                    ("DELETE FROM messages WHERE id = $id", [("$id", messageId)]),
                ],
                cancellation);
            foreach (string file in attached)
            {
                files.Delete(file);
            }
        }
    }

    /// <inheritdoc />
    public async Task SetContact(string userId, string otherId, bool saved, CancellationToken cancellation = default)
        => await SetMark("message_contacts", userId, otherId, saved, cancellation);

    /// <inheritdoc />
    public async Task SetBlocked(string userId, string otherId, bool blocked, CancellationToken cancellation = default)
    {
        await SetMark("message_blocks", userId, otherId, blocked, cancellation);
        if (blocked)
        {
            await MarkRead(userId, otherId, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task<int> Unread(string userId, CancellationToken cancellation = default)
        => (int)await database.Scalar<long>("SELECT COUNT(*) FROM messages WHERE recipient_id = $me AND seen = 0", [("$me", userId)], cancellation);

    /// <inheritdoc />
    public async Task CheckFiles(string userId, string otherId, CancellationToken cancellation = default)
    {
        if (!await IsReachable(userId, await users.Find(otherId, cancellation), cancellation))
        {
            throw new PortalException(unreachable);
        }

        if (!await Accepts(userId, otherId, cancellation))
        {
            throw new PortalException("Files can be sent once they write back or save you as a contact.");
        }
    }

    private async Task<bool> IsReachable(string userId, User? other, CancellationToken cancellation)
        => other is { IsUnconfirmed: false, IsDisabled: false, PasswordHash: not null }
            && other.Id != userId
            && !await Has("SELECT 1 FROM message_blocks WHERE (user_id = $other AND other_id = $me) OR (user_id = $me AND other_id = $other)", userId, other.Id, cancellation);

    // Whether the other has written to this account or saved it, which makes it no stranger.
    private Task<bool> Accepts(string userId, string otherId, CancellationToken cancellation)
        => Has(
            "SELECT 1 FROM message_written WHERE user_id = $other AND other_id = $me UNION ALL SELECT 1 FROM message_contacts WHERE user_id = $other AND other_id = $me",
            userId,
            otherId,
            cancellation);

    // How many strangers were messaged in the last day is kept apart from the messages, so that deleting one gives nothing back.
    private async Task CountStranger(string userId, bool admin, string otherId, CancellationToken cancellation)
    {
        int most = (await policy.Settings(cancellation)).StrangersADay;
        long others = await database.Scalar<long>(
            "SELECT COUNT(*) FROM message_strangers WHERE user_id = $me AND other_id <> $other AND written > $since",
            [("$me", userId), ("$other", otherId), ("$since", (time.GetUtcNow() - day).ToUnixTimeSeconds())],
            cancellation);
        bool counted = await database.Scalar<long>(
            "SELECT COUNT(*) FROM message_strangers WHERE user_id = $me AND other_id = $other AND written > $since",
            [("$me", userId), ("$other", otherId), ("$since", (time.GetUtcNow() - day).ToUnixTimeSeconds())],
            cancellation) > 0;
        if (!admin && !counted && most > 0 && others >= most)
        {
            throw new PortalException("You have messaged too many new people today. Try again tomorrow.");
        }
    }

    private async Task SetMark(string table, string userId, string otherId, bool set, CancellationToken cancellation)
    {
        using IDisposable pass = await gate.Enter(cancellation);
        if (set && (otherId == userId || await users.Find(otherId, cancellation) is not { IsUnconfirmed: false }))
        {
            throw new PortalException("There is no such account.");
        }

        await database.Execute(
            set ? $"INSERT OR IGNORE INTO {table}(user_id, other_id) VALUES($me, $other)" : $"DELETE FROM {table} WHERE user_id = $me AND other_id = $other",
            [("$me", userId), ("$other", otherId)],
            cancellation);
    }

    private async Task<bool> Has(string query, string userId, string otherId, CancellationToken cancellation)
        => await database.Scalar<long>($"SELECT EXISTS ({query})", [("$me", userId), ("$other", otherId)], cancellation) != 0;

    private async Task<HashSet<string>> Set(string table, string userId, CancellationToken cancellation)
        => [.. await database.Query($"SELECT other_id FROM {table} WHERE user_id = $me", row => row.GetString(0), [("$me", userId)], cancellation)];

    private async Task<IReadOnlyList<MessagePerson>> Listed(string table, string userId, HashSet<string> contacts, CancellationToken cancellation)
    {
        List<MessagePerson> found = [];
        foreach (string id in await database.Query(
            $"SELECT t.other_id FROM {table} t JOIN users u ON u.id = t.other_id WHERE t.user_id = $me ORDER BY u.name_key",
            row => row.GetString(0),
            [("$me", userId)],
            cancellation))
        {
            found.Add(Describe(await users.Find(id, cancellation), id, contacts));
        }

        return found;
    }

    private async Task<IReadOnlyList<MessageFileRow>> Attached(long messageId, CancellationToken cancellation)
        => await database.Query(
            "SELECT id, name, size, expires FROM message_files WHERE message_id = $id ORDER BY created, rowid",
            row =>
            {
                string id = row.GetString(0);
                DateTimeOffset expires = DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(3));
                return new MessageFileRow { Id = id, Name = row.GetString(1), Size = row.GetInt64(2), Expires = expires, Expired = expires <= time.GetUtcNow() || !files.Has(id) };
            },
            [("$id", messageId)],
            cancellation);

    private MessagePerson Describe(User? user, string id, HashSet<string> contacts)
        => user is null
            ? new MessagePerson { Id = id, Name = "Deleted User", IsDeleted = true }
            : new MessagePerson
            {
                Id = id,
                Name = user.Name.Length > 0 ? user.Name : "Unnamed",
                Avatar = user.AvatarVersion,
                IsVerified = user.IsVerified,
                IsContact = contacts.Contains(id),
            };

    // What people type is compared as names are, or not at all when it cannot be.
    private string Key(string query)
    {
        try
        {
            return PersonName.Key(query);
        }
        catch (ArgumentException)
        {
            return "\0";
        }
    }

    private string Shorten(string text)
    {
        string line = text.ReplaceLineEndings(" ");
        return line.Length <= 120 ? line : $"{line[..(char.IsHighSurrogate(line[118]) ? 118 : 119)]}...";
    }
}
