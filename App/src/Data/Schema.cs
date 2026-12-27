namespace Markwardt.Portal;

/// <summary>
/// The tables of the database.
/// </summary>
internal static class Schema
{
    /// <summary>Gets the columns added to tables that may already be there without them.</summary>
    public static IReadOnlyList<(string Table, string Column, string Definition)> Columns { get; } =
    [
        ("apps", "pending_version", "TEXT"),
        ("apps", "bundled", "INTEGER NOT NULL DEFAULT 0"),
        ("apps", "source_token", "TEXT"),
        ("users", "name", "TEXT NOT NULL DEFAULT ''"),
        ("users", "verified", "INTEGER NOT NULL DEFAULT 0"),
        ("users", "pending", "INTEGER NOT NULL DEFAULT 0"),
        ("users", "signup", "INTEGER NOT NULL DEFAULT 0"),
    ];

    /// <summary>Gets the statements that create what is missing.</summary>
    public static string Text { get; } = """
        CREATE TABLE IF NOT EXISTS users(id TEXT PRIMARY KEY, email TEXT NOT NULL UNIQUE COLLATE NOCASE, password TEXT, disabled INTEGER NOT NULL DEFAULT 0, created INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS roles(id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL UNIQUE COLLATE NOCASE);
        INSERT OR IGNORE INTO roles(id, name) VALUES(1, 'Admin');
        CREATE TABLE IF NOT EXISTS apps(id TEXT PRIMARY KEY, repository TEXT NOT NULL, subdomain TEXT NOT NULL UNIQUE COLLATE NOCASE, manifest TEXT NOT NULL, version TEXT NOT NULL, previous_version TEXT, latest_version TEXT, enabled INTEGER NOT NULL DEFAULT 1, sender_name TEXT, sender_address TEXT, sdk_version TEXT, error TEXT, key_hash TEXT);
        CREATE TABLE IF NOT EXISTS app_settings(app_id TEXT NOT NULL REFERENCES apps(id) ON DELETE CASCADE, name TEXT NOT NULL, value TEXT NOT NULL, PRIMARY KEY(app_id, name));
        CREATE TABLE IF NOT EXISTS user_roles(user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, role_id INTEGER NOT NULL REFERENCES roles(id) ON DELETE CASCADE, PRIMARY KEY(user_id, role_id));
        CREATE TABLE IF NOT EXISTS role_permissions(role_id INTEGER NOT NULL REFERENCES roles(id) ON DELETE CASCADE, app_id TEXT NOT NULL REFERENCES apps(id) ON DELETE CASCADE, permission TEXT NOT NULL, PRIMARY KEY(role_id, app_id, permission));
        CREATE TABLE IF NOT EXISTS sessions(id TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, parent TEXT REFERENCES sessions(id) ON DELETE CASCADE, app_id TEXT REFERENCES apps(id) ON DELETE CASCADE, renewed INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS tokens(id TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, expires INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS settings(name TEXT PRIMARY KEY, value TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS email_changes(id TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, email TEXT NOT NULL, expires INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS invites(id TEXT PRIMARY KEY, code TEXT NOT NULL UNIQUE, app_id TEXT REFERENCES apps(id) ON DELETE CASCADE, uses INTEGER, used INTEGER NOT NULL DEFAULT 0, expires INTEGER, approval INTEGER NOT NULL, signup INTEGER NOT NULL, return_path TEXT NOT NULL, revoked INTEGER NOT NULL DEFAULT 0, created INTEGER NOT NULL);
        CREATE TABLE IF NOT EXISTS invite_members(invite_id TEXT NOT NULL REFERENCES invites(id) ON DELETE CASCADE, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, joined INTEGER NOT NULL, PRIMARY KEY(invite_id, user_id));
        CREATE TABLE IF NOT EXISTS mail(id INTEGER PRIMARY KEY AUTOINCREMENT, app_id TEXT, sender_name TEXT, sender_address TEXT, recipient TEXT NOT NULL, reply_to TEXT, subject TEXT NOT NULL, text TEXT, html TEXT, status TEXT NOT NULL, attempts INTEGER NOT NULL DEFAULT 0, next_attempt INTEGER NOT NULL, error TEXT, created INTEGER NOT NULL);
        """;
}
