namespace Markwardt.Portal;

/// <summary>
/// The portal's SQLite database. Parameters are name and value pairs.
/// </summary>
internal interface IDatabase
{
    /// <summary>Creates the tables that are missing.</summary>
    Task Initialize(CancellationToken cancellation = default);

    /// <summary>
    /// Takes out what this version no longer uses. Only once it is staying: the version before runs on the same database
    /// until then, and needs it.
    /// </summary>
    /// <param name="cancellation">Cancels the removal.</param>
    /// <returns>Once removed.</returns>
    Task Prune(CancellationToken cancellation = default);

    /// <summary>Runs a statement and returns how many rows it changed.</summary>
    Task<int> Execute(string sql, IReadOnlyList<(string Name, object? Value)>? parameters = null, CancellationToken cancellation = default);

    /// <summary>Runs a query and maps each row.</summary>
    Task<IReadOnlyList<T>> Query<T>(string sql, Func<SqliteDataReader, T> map, IReadOnlyList<(string Name, object? Value)>? parameters = null, CancellationToken cancellation = default);

    /// <summary>Runs a query and returns the first value of the first row.</summary>
    Task<T?> Scalar<T>(string sql, IReadOnlyList<(string Name, object? Value)>? parameters = null, CancellationToken cancellation = default);

    /// <summary>Runs several statements so that all or none take effect.</summary>
    Task Batch(IReadOnlyList<(string Sql, IReadOnlyList<(string Name, object? Value)> Parameters)> statements, CancellationToken cancellation = default);

    /// <summary>Writes a consistent copy of the database to a new file only the portal's account can read.</summary>
    Task Copy(string path, CancellationToken cancellation = default);

    /// <summary>Checks that a copy is whole.</summary>
    /// <exception cref="PortalException">It is not.</exception>
    Task Check(string path, CancellationToken cancellation = default);

    /// <summary>
    /// Takes the data back from a copy, all of it or none. What says where large data is now, what has been deleted,
    /// the state of the installation and current sign-ins are not put back to then; password links and codes are dropped.
    /// </summary>
    Task Restore(string path, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Database(string path) : IDatabase
{
    // What describes this installation and its drives now, rather than what people keep in the portal.
    private readonly string[] kept = ["maintenance", "maintenance.message", "local_admin", "deletions.copy"];
    private readonly string[] keptPrefixes = ["spaces.", "backup.", "restore.", "update."];

    private readonly string connectionString = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, DefaultTimeout = 30 }.ToString();

    /// <inheritdoc />
    public async Task Initialize(CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await Execute("PRAGMA journal_mode=WAL", cancellation: cancellation);

        // Changes made here only ever add to the schema, so that the previous version of the portal still runs after a fall back.
        await Execute(Schema.Text, cancellation: cancellation);
        foreach ((string table, string column, string definition) in Schema.Columns)
        {
            if (await Scalar<long>("SELECT COUNT(*) FROM pragma_table_info($table) WHERE name = $column", [("$table", table), ("$column", column)], cancellation) == 0)
            {
                await Execute($"ALTER TABLE {table} ADD COLUMN {column} {definition}", cancellation: cancellation);
            }
        }

        await Execute(Schema.Indexes, cancellation: cancellation);

        // These go at once, not after the update is confirmed: nothing may send or use them meanwhile.
        if (await Has("mail", "app_id", cancellation))
        {
            // Mail a module queued, which nothing sends any more.
            await Execute("DELETE FROM mail WHERE app_id IS NOT NULL", cancellation: cancellation);
        }

        if (await Has("tokens", "kind", cancellation))
        {
            // Links that confirmed a new account, which must not set passwords now that nothing tells them apart.
            await Execute("DELETE FROM tokens WHERE kind <> ''", cancellation: cancellation);
        }

        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    /// <inheritdoc />
    public async Task Prune(CancellationToken cancellation = default)
    {
        foreach ((string table, string column) in Schema.Unused)
        {
            if (await Has(table, column, cancellation))
            {
                await Execute($"ALTER TABLE {table} DROP COLUMN {column}", cancellation: cancellation);
            }
        }

        await Execute("DROP TABLE IF EXISTS role_permissions", cancellation: cancellation);
        await Execute("DROP TABLE IF EXISTS email_changes", cancellation: cancellation);
        await Execute("DELETE FROM settings WHERE name LIKE 'module.ran.%' OR name = 'upgrade.roles'", cancellation: cancellation);
        if (await Has("sessions", "parent", cancellation))
        {
            await RebuildSessions(cancellation);
        }
    }

    /// <inheritdoc />
    public async Task<int> Execute(string sql, IReadOnlyList<(string Name, object? Value)>? parameters = null, CancellationToken cancellation = default)
    {
        await using SqliteConnection connection = await Open(cancellation);
        await using SqliteCommand command = Command(connection, sql, parameters);
        return await command.ExecuteNonQueryAsync(cancellation);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<T>> Query<T>(string sql, Func<SqliteDataReader, T> map, IReadOnlyList<(string Name, object? Value)>? parameters = null, CancellationToken cancellation = default)
    {
        await using SqliteConnection connection = await Open(cancellation);
        await using SqliteCommand command = Command(connection, sql, parameters);
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellation);
        List<T> rows = [];
        while (await reader.ReadAsync(cancellation))
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    /// <inheritdoc />
    public async Task<T?> Scalar<T>(string sql, IReadOnlyList<(string Name, object? Value)>? parameters = null, CancellationToken cancellation = default)
    {
        await using SqliteConnection connection = await Open(cancellation);
        await using SqliteCommand command = Command(connection, sql, parameters);
        object? value = await command.ExecuteScalarAsync(cancellation);
        return value is null or DBNull ? default : (T)Convert.ChangeType(value, typeof(T), CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    public async Task Batch(IReadOnlyList<(string Sql, IReadOnlyList<(string Name, object? Value)> Parameters)> statements, CancellationToken cancellation = default)
    {
        await using SqliteConnection connection = await Open(cancellation);
        await using SqliteTransaction transaction = connection.BeginTransaction();
        foreach ((string sql, IReadOnlyList<(string Name, object? Value)> parameters) in statements)
        {
            await using SqliteCommand command = Command(connection, sql, parameters);
            command.Transaction = transaction;
            await command.ExecuteNonQueryAsync(cancellation);
        }

        await transaction.CommitAsync(cancellation);
    }

    /// <inheritdoc />
    public async Task Copy(string path, CancellationToken cancellation = default)
    {
        UnixFileMode own = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        // Made empty first, so that it is never readable by anyone else.
        await using (new FileStream(path, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = own }))
        {
        }

        await using SqliteConnection source = await Open(cancellation);
        await using SqliteConnection target = new(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        await target.OpenAsync(cancellation);
        source.BackupDatabase(target);

        // One file, with nothing written beside it when it is read again.
        await using SqliteCommand command = Command(target, "PRAGMA journal_mode=DELETE", null);
        await command.ExecuteNonQueryAsync(cancellation);
    }

    /// <inheritdoc />
    public async Task Check(string path, CancellationToken cancellation = default)
    {
        try
        {
            await using SqliteConnection connection = new(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            await connection.OpenAsync(cancellation);
            await using SqliteCommand command = Command(connection, "PRAGMA integrity_check", null);
            if (await command.ExecuteScalarAsync(cancellation) is not "ok")
            {
                throw new PortalException("The backup's database is damaged.");
            }
        }
        catch (SqliteException exception)
        {
            throw new PortalException($"The backup's database cannot be read: {exception.Message}");
        }
    }

    /// <inheritdoc />
    public async Task Restore(string path, CancellationToken cancellation = default)
    {
        // A connection of its own: foreign keys are off while tables are filled, which must not be left so for others.
        await using SqliteConnection connection = new(new SqliteConnectionStringBuilder(connectionString) { Pooling = false, ForeignKeys = false }.ToString());
        await connection.OpenAsync(cancellation);
        await Run(connection, null, "ATTACH DATABASE $path AS backup", [("$path", path)], cancellation);
        await using SqliteTransaction transaction = connection.BeginTransaction();
        foreach (string table in await Names(connection, transaction, "SELECT name FROM main.sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'", cancellation))
        {
            // Current sign-ins stay, and are pruned below; which modules have heard of deletions is asked anew.
            if (table is "sessions" or "push_subscriptions" or "mail" or "deletion_modules")
            {
                continue;
            }

            // A link or code that was used or replaced since would work again.
            if (table is "tokens" or "codes")
            {
                await Run(connection, transaction, $"DELETE FROM main.{table}", null, cancellation);
                continue;
            }

            // Where data is, and what was deleted, is a matter of now: the backup only adds what is not known.
            bool adds = table is "spaces" or "space_assignments" or "deletions";
            string filter = string.Empty;
            if (table == "settings")
            {
                filter = $"name NOT IN ({string.Join(", ", kept.Select(name => $"'{name}'"))}) AND {string.Join(" AND ", keptPrefixes.Select(prefix => $"name NOT LIKE '{prefix}%'"))}";
            }

            if (!adds)
            {
                await Run(connection, transaction, $"DELETE FROM main.{table}{(filter.Length > 0 ? $" WHERE {filter}" : string.Empty)}", null, cancellation);
            }

            // Only what both have: a backup of an earlier version lacks what was added since.
            IReadOnlyList<string> source = await Names(connection, transaction, $"SELECT name FROM pragma_table_info('{table}', 'backup')", cancellation);
            string columns = string.Join(", ", (await Names(connection, transaction, $"SELECT name FROM pragma_table_info('{table}', 'main')", cancellation)).Intersect(source));
            if (columns.Length == 0)
            {
                continue;
            }

            await Run(connection, transaction, $"INSERT {(adds ? "OR IGNORE " : string.Empty)}INTO main.{table}({columns}) SELECT {columns} FROM backup.{table}{(filter.Length > 0 ? $" WHERE {filter}" : string.Empty)}", null, cancellation);
        }

        await Run(connection, transaction, "DELETE FROM sessions WHERE user_id NOT IN (SELECT id FROM users)", null, cancellation);
        await Run(connection, transaction, "DELETE FROM push_subscriptions WHERE user_id NOT IN (SELECT id FROM users) OR session_id NOT IN (SELECT id FROM sessions)", null, cancellation);

        // Whatever else refers to what is not there, as the current mail of accounts made since does not.
        while (await Names(connection, transaction, "SELECT \"table\" || ' ' || rowid FROM pragma_foreign_key_check WHERE rowid IS NOT NULL", cancellation) is { Count: > 0 } broken)
        {
            foreach (string[] row in broken.Select(row => row.Split(' ')))
            {
                await Run(connection, transaction, $"DELETE FROM main.{row[0]} WHERE rowid = {long.Parse(row[1], CultureInfo.InvariantCulture)}", null, cancellation);
            }
        }

        await transaction.CommitAsync(cancellation);
    }

    private async Task<bool> Has(string table, string column, CancellationToken cancellation)
        => await Scalar<long>("SELECT COUNT(*) FROM pragma_table_info($table) WHERE name = $column", [("$table", table), ("$column", column)], cancellation) > 0;

    // Columns that refer to other rows cannot be dropped, so the table is made anew with the sign-ins of the portal itself.
    private async Task RebuildSessions(CancellationToken cancellation)
    {
        // Foreign keys off, so that dropping the old table takes no push subscriptions with it.
        await using SqliteConnection connection = new(new SqliteConnectionStringBuilder(connectionString) { Pooling = false, ForeignKeys = false }.ToString());
        await connection.OpenAsync(cancellation);
        await using SqliteTransaction transaction = connection.BeginTransaction();
        foreach (string statement in Schema.RebuildSessions)
        {
            await Run(connection, transaction, statement, null, cancellation);
        }

        await transaction.CommitAsync(cancellation);
    }

    private async Task Run(SqliteConnection connection, SqliteTransaction? transaction, string sql, IReadOnlyList<(string Name, object? Value)>? parameters, CancellationToken cancellation)
    {
        await using SqliteCommand command = Command(connection, sql, parameters);
        command.Transaction = transaction;
        await command.ExecuteNonQueryAsync(cancellation);
    }

    private async Task<IReadOnlyList<string>> Names(SqliteConnection connection, SqliteTransaction transaction, string sql, CancellationToken cancellation)
    {
        await using SqliteCommand command = Command(connection, sql, null);
        command.Transaction = transaction;
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellation);
        List<string> names = [];
        while (await reader.ReadAsync(cancellation))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private async Task<SqliteConnection> Open(CancellationToken cancellation)
    {
        SqliteConnection connection = new(connectionString);
        await connection.OpenAsync(cancellation);
        return connection;
    }

    private SqliteCommand Command(SqliteConnection connection, string sql, IReadOnlyList<(string Name, object? Value)>? parameters)
    {
        SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        foreach ((string name, object? value) in parameters ?? [])
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }
}
