namespace Markwardt.Portal.Dev;

/// <summary>Documents in SQLite files. The schema is one table, which only ever grows.</summary>
internal interface IDatabase
{
    /// <summary>Reads every document of a file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="documents">Where they go.</param>
    /// <param name="cancellation">Cancels the read.</param>
    /// <returns>A task.</returns>
    Task Load(string file, IReadOnlyList<IDocuments> documents, CancellationToken cancellation = default);

    /// <summary>Writes changes of documents at once.</summary>
    /// <param name="file">The file.</param>
    /// <param name="writes">The changes.</param>
    /// <param name="cancellation">Cancels the write.</param>
    /// <returns>A task.</returns>
    Task Save(string file, IReadOnlyList<DocumentWrite> writes, CancellationToken cancellation = default);

    /// <summary>Rewrites a file so that nothing of what was deleted or replaced stays in it.</summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>A task that ends when it is done.</returns>
    Task Compact(string file, CancellationToken cancellation = default);

    /// <summary>Copies a database that may be in use.</summary>
    /// <param name="file">The file.</param>
    /// <param name="destination">The copy.</param>
    /// <param name="cancellation">Cancels the copy.</param>
    /// <returns>A task.</returns>
    Task Copy(string file, string destination, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Database : IDatabase
{
    /// <inheritdoc />
    public async Task Load(string file, IReadOnlyList<IDocuments> documents, CancellationToken cancellation = default)
    {
        await using SqliteConnection connection = await Open(file, cancellation);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT kind, id, json FROM documents";
        await using SqliteDataReader reader = await command.ExecuteReaderAsync(cancellation);
        Dictionary<string, IDocuments> kinds = documents.ToDictionary(item => item.Kind);
        while (await reader.ReadAsync(cancellation))
        {
            if (kinds.TryGetValue(reader.GetString(0), out IDocuments? target))
            {
                target.Load(reader.GetString(1), reader.GetString(2));
            }
        }
    }

    /// <inheritdoc />
    public async Task Save(string file, IReadOnlyList<DocumentWrite> writes, CancellationToken cancellation = default)
    {
        await using SqliteConnection connection = await Open(file, cancellation);
        await using SqliteTransaction transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellation);
        foreach (DocumentWrite write in writes)
        {
            await using SqliteCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = write.Json is null
                ? "DELETE FROM documents WHERE kind = $kind AND id = $id"
                : "INSERT INTO documents (kind, id, json) VALUES ($kind, $id, $json) ON CONFLICT (kind, id) DO UPDATE SET json = $json";
            command.Parameters.AddWithValue("$kind", write.Kind);
            command.Parameters.AddWithValue("$id", write.Id);
            if (write.Json is not null)
            {
                command.Parameters.AddWithValue("$json", write.Json);
            }

            await command.ExecuteNonQueryAsync(cancellation);
        }

        await transaction.CommitAsync(cancellation);
    }

    /// <inheritdoc />
    public async Task Copy(string file, string destination, CancellationToken cancellation = default)
    {
        await using SqliteConnection source = await Open(file, cancellation);
        await using SqliteConnection target = await Open(destination, cancellation);
        source.BackupDatabase(target);
    }

    /// <inheritdoc />
    public async Task Compact(string file, CancellationToken cancellation = default)
    {
        await using SqliteConnection connection = await Open(file, cancellation);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "VACUUM";
        await command.ExecuteNonQueryAsync(cancellation);
    }

    private async Task<SqliteConnection> Open(string file, CancellationToken cancellation = default)
    {
        bool isNew = !File.Exists(file);
        SqliteConnection connection = new(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        await connection.OpenAsync(cancellation);
        if (isNew && !OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE IF NOT EXISTS documents (kind TEXT NOT NULL, id TEXT NOT NULL, json TEXT NOT NULL, PRIMARY KEY (kind, id))";
        await command.ExecuteNonQueryAsync(cancellation);
        return connection;
    }
}
