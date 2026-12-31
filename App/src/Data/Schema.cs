namespace Markwardt.Portal;

/// <summary>
/// The tables of the database.
/// </summary>
internal static class Schema
{
    /// <summary>Gets the columns added to tables that may already be there without them.</summary>
    public static IReadOnlyList<(string Table, string Column, string Definition)> Columns { get; } =
    [
        ("users", "name", "TEXT NOT NULL DEFAULT ''"),
        ("users", "verified", "INTEGER NOT NULL DEFAULT 0"),
        ("users", "pending", "INTEGER NOT NULL DEFAULT 0"),
        ("users", "signup", "INTEGER NOT NULL DEFAULT 0"),
        ("users", "unproven", "INTEGER NOT NULL DEFAULT 0"),
        ("users", "name_key", "TEXT NOT NULL DEFAULT ''"),
        ("mail", "user_id", "TEXT"),
        ("push_subscriptions", "host", "TEXT NOT NULL DEFAULT ''"),
    ];

    /// <summary>Gets the statements that run once the columns are there.</summary>
    public static string Indexes { get; } = "CREATE INDEX IF NOT EXISTS users_name_key ON users(name_key);";

    /// <summary>Gets the columns of earlier portals that are no longer used.</summary>
    public static IReadOnlyList<(string Table, string Column)> Unused { get; } =
    [
        ("tokens", "kind"),
        ("apps", "repository"),
        ("apps", "manifest"),
        ("apps", "version"),
        ("apps", "previous_version"),
        ("apps", "latest_version"),
        ("apps", "sender_name"),
        ("apps", "sender_address"),
        ("apps", "sdk_version"),
        ("apps", "error"),
        ("apps", "key_hash"),
        ("apps", "pending_version"),
        ("apps", "bundled"),
        ("apps", "source_token"),
        ("mail", "app_id"),
        ("mail", "sender_name"),
        ("mail", "sender_address"),
    ];

    /// <summary>Gets the statements that make the sessions of an earlier portal those of this one.</summary>
    public static IReadOnlyList<string> RebuildSessions { get; } =
    [
        "CREATE TABLE sessions_new(id TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, renewed INTEGER NOT NULL)",
        "INSERT INTO sessions_new(id, user_id, renewed) SELECT id, user_id, renewed FROM sessions WHERE parent IS NULL AND app_id IS NULL",
        "DROP TABLE sessions",
        "ALTER TABLE sessions_new RENAME TO sessions",
        "DELETE FROM push_subscriptions WHERE session_id NOT IN (SELECT id FROM sessions)",
    ];

    /// <summary>Gets the statements that create what is missing.</summary>
    public static string Text { get; } = """
        CREATE TABLE IF NOT EXISTS users(id TEXT PRIMARY KEY, email TEXT NOT NULL UNIQUE COLLATE NOCASE, password TEXT, disabled INTEGER NOT NULL DEFAULT 0, created INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS roles(id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL UNIQUE COLLATE NOCASE);
        INSERT OR IGNORE INTO roles(id, name) VALUES(1, 'Admin');
        CREATE TABLE IF NOT EXISTS apps(id TEXT PRIMARY KEY, subdomain TEXT NOT NULL UNIQUE COLLATE NOCASE, enabled INTEGER NOT NULL DEFAULT 1);
        CREATE TABLE IF NOT EXISTS app_addresses(subdomain TEXT PRIMARY KEY COLLATE NOCASE, app_id TEXT NOT NULL REFERENCES apps(id) ON DELETE CASCADE);
        CREATE TABLE IF NOT EXISTS app_settings(app_id TEXT NOT NULL REFERENCES apps(id) ON DELETE CASCADE, name TEXT NOT NULL, value TEXT NOT NULL, PRIMARY KEY(app_id, name));
        CREATE TABLE IF NOT EXISTS user_roles(user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, role_id INTEGER NOT NULL REFERENCES roles(id) ON DELETE CASCADE, PRIMARY KEY(user_id, role_id));
        CREATE TABLE IF NOT EXISTS sessions(id TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, renewed INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS tokens(id TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, expires INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS settings(name TEXT PRIMARY KEY, value TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS codes(id TEXT PRIMARY KEY, account TEXT NOT NULL, hash TEXT NOT NULL, user_id TEXT, email TEXT, session_id TEXT, tries INTEGER NOT NULL, expires INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS invites(id TEXT PRIMARY KEY, code TEXT NOT NULL UNIQUE, app_id TEXT REFERENCES apps(id) ON DELETE CASCADE, uses INTEGER, used INTEGER NOT NULL DEFAULT 0, expires INTEGER, approval INTEGER NOT NULL, signup INTEGER NOT NULL, return_path TEXT NOT NULL, revoked INTEGER NOT NULL DEFAULT 0, created INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS invite_members(invite_id TEXT NOT NULL REFERENCES invites(id) ON DELETE CASCADE, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, joined INTEGER NOT NULL, PRIMARY KEY(invite_id, user_id));
        CREATE TABLE IF NOT EXISTS user_grants(user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, scope TEXT NOT NULL, role TEXT NOT NULL, PRIMARY KEY(user_id, scope, role));
        CREATE TABLE IF NOT EXISTS avatars(user_id TEXT PRIMARY KEY REFERENCES users(id) ON DELETE CASCADE, version TEXT NOT NULL, type TEXT NOT NULL, image BLOB NOT NULL);
        CREATE TABLE IF NOT EXISTS passkeys(id TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, name TEXT NOT NULL, public_key BLOB NOT NULL, created INTEGER NOT NULL, sign_count INTEGER NOT NULL, transports TEXT NOT NULL, user_verified INTEGER NOT NULL, backup_eligible INTEGER NOT NULL, backed_up INTEGER NOT NULL, attestation BLOB NOT NULL, client_data BLOB NOT NULL);
        CREATE TABLE IF NOT EXISTS invite_signups(user_id TEXT PRIMARY KEY REFERENCES users(id) ON DELETE CASCADE, invite_id TEXT NOT NULL REFERENCES invites(id) ON DELETE CASCADE);
        CREATE TABLE IF NOT EXISTS name_holds(email TEXT PRIMARY KEY COLLATE NOCASE, name_key TEXT NOT NULL, expires INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS mail(id INTEGER PRIMARY KEY AUTOINCREMENT, recipient TEXT NOT NULL, reply_to TEXT, subject TEXT NOT NULL, text TEXT, html TEXT, status TEXT NOT NULL, attempts INTEGER NOT NULL DEFAULT 0, next_attempt INTEGER NOT NULL, error TEXT, created INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS messages(id INTEGER PRIMARY KEY AUTOINCREMENT, sender_id TEXT NOT NULL, recipient_id TEXT NOT NULL, text TEXT NOT NULL, created INTEGER NOT NULL, seen INTEGER NOT NULL DEFAULT 0);
        CREATE INDEX IF NOT EXISTS messages_sender ON messages(sender_id, recipient_id);
        CREATE INDEX IF NOT EXISTS messages_recipient ON messages(recipient_id, seen);
        CREATE TABLE IF NOT EXISTS message_files(id TEXT PRIMARY KEY, user_id TEXT NOT NULL, message_id INTEGER, name TEXT NOT NULL, size INTEGER NOT NULL, created INTEGER NOT NULL, expires INTEGER);
        CREATE INDEX IF NOT EXISTS message_files_message ON message_files(message_id);
        CREATE TABLE IF NOT EXISTS message_contacts(user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, other_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, PRIMARY KEY(user_id, other_id));
        CREATE TABLE IF NOT EXISTS message_blocks(user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, other_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, PRIMARY KEY(user_id, other_id));
        CREATE TABLE IF NOT EXISTS message_written(user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, other_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, PRIMARY KEY(user_id, other_id));
        CREATE TABLE IF NOT EXISTS message_strangers(user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, other_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, written INTEGER NOT NULL, PRIMARY KEY(user_id, other_id));
        CREATE TABLE IF NOT EXISTS message_uploads(id INTEGER PRIMARY KEY AUTOINCREMENT, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, address TEXT NOT NULL, size INTEGER NOT NULL, created INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS message_reports(id INTEGER PRIMARY KEY AUTOINCREMENT, message_id INTEGER NOT NULL, sender_id TEXT NOT NULL, reporter_id TEXT NOT NULL, text TEXT NOT NULL, sent INTEGER NOT NULL, created INTEGER NOT NULL, UNIQUE(message_id, reporter_id));
        CREATE TABLE IF NOT EXISTS message_report_files(report_id INTEGER NOT NULL REFERENCES message_reports(id) ON DELETE CASCADE, id TEXT NOT NULL, name TEXT NOT NULL, size INTEGER NOT NULL, PRIMARY KEY(report_id, id));
        CREATE TABLE IF NOT EXISTS push_subscriptions(id TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, session_id TEXT NOT NULL REFERENCES sessions(id) ON DELETE CASCADE, endpoint TEXT NOT NULL, p256dh TEXT NOT NULL, auth TEXT NOT NULL, created INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS notices(id INTEGER PRIMARY KEY AUTOINCREMENT, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, module TEXT NOT NULL, kind TEXT NOT NULL, thing TEXT NOT NULL, scope TEXT NOT NULL, title TEXT NOT NULL, text TEXT NOT NULL, path TEXT NOT NULL, names TEXT NOT NULL, created INTEGER NOT NULL, seen INTEGER NOT NULL DEFAULT 0);
        CREATE INDEX IF NOT EXISTS notices_user ON notices(user_id, seen);
        CREATE INDEX IF NOT EXISTS notices_thing ON notices(module, thing);
        CREATE TABLE IF NOT EXISTS notice_choices(user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, module TEXT NOT NULL, kind TEXT NOT NULL, is_on INTEGER NOT NULL, PRIMARY KEY(user_id, module, kind));
        CREATE TABLE IF NOT EXISTS spaces(id TEXT PRIMARY KEY, name TEXT NOT NULL, path TEXT NOT NULL, created INTEGER NOT NULL, removed INTEGER NOT NULL DEFAULT 0);
        CREATE TABLE IF NOT EXISTS space_assignments(app_id TEXT NOT NULL, grp TEXT NOT NULL, item TEXT NOT NULL DEFAULT '', space_id TEXT NOT NULL, PRIMARY KEY(app_id, grp, item));
        CREATE TABLE IF NOT EXISTS deletions(user_id TEXT PRIMARY KEY, with_content INTEGER NOT NULL, deleted INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS deletion_modules(user_id TEXT NOT NULL REFERENCES deletions(user_id) ON DELETE CASCADE, app_id TEXT NOT NULL, PRIMARY KEY(user_id, app_id));
        """;
}
