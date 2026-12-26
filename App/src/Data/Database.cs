namespace Markwardt.Portal;

/// <summary>
/// The portal's SQLite database. Parameters are name and value pairs.
/// </summary>
internal interface IDatabase
{
    /// <summary>Creates the tables that are missing.</summary>
    Task Initialize(CancellationToken cancellation = default);

    /// <summary>Runs a statement and returns how many rows it changed.</summary>
    Task<int> Execute(string sql, IReadOnlyList<(string Name, object? Value)>? parameters = null, CancellationToken cancellation = default);

    /// <summary>Runs a query and maps each row.</summary>
    Task<IReadOnlyList<T>> Query<T>(string sql, Func<SqliteDataReader, T> map, IReadOnlyList<(string Name, object? Value)>? parameters = null, CancellationToken cancellation = default);

    /// <summary>Runs a query and returns the first value of the first row.</summary>
    Task<T?> Scalar<T>(string sql, IReadOnlyList<(string Name, object? Value)>? parameters = null, CancellationToken cancellation = default);

    /// <summary>Runs several statements so that all or none take effect.</summary>
    Task Batch(IReadOnlyList<(string Sql, IReadOnlyList<(string Name, object? Value)> Parameters)> statements, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Database(string path) : IDatabase
{
    private readonly string connectionString = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, DefaultTimeout = 30 }.ToString();

    /// <inheritdoc />
    public async Task Initialize(CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await Execute("PRAGMA journal_mode=WAL", cancellation: cancellation);

        // Changes to the schema only ever add to it, so that the previous version of the portal still runs after a fall back.
        await Execute(Schema.Text, cancellation: cancellation);
        foreach ((string table, string column, string definition) in Schema.Columns)
        {
            if (await Scalar<long>("SELECT COUNT(*) FROM pragma_table_info($table) WHERE name = $column", [("$table", table), ("$column", column)], cancellation) == 0)
            {
                await Execute($"ALTER TABLE {table} ADD COLUMN {column} {definition}", cancellation: cancellation);
            }
        }

        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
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
