namespace Markwardt.Portal.Sample;

/// <summary>
/// Counts visits in a database in the module's data folder.
/// </summary>
internal interface IVisits
{
    /// <summary>Counts one more visit and returns how many there were.</summary>
    Task<long> Add(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Visits(IPortal portal) : IVisits
{
    /// <inheritdoc />
    public async Task<long> Add(CancellationToken cancellation = default)
    {
        // Not pooled, so that nothing of it stays open between requests.
        await using SqliteConnection connection = new($"Data Source={Path.Combine(portal.DataFolder, "sample.db")};Pooling=False");
        await connection.OpenAsync(cancellation);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE IF NOT EXISTS visits(at TEXT); INSERT INTO visits VALUES(datetime('now')); SELECT COUNT(*) FROM visits";
        return (long)(await command.ExecuteScalarAsync(cancellation))!;
    }
}
