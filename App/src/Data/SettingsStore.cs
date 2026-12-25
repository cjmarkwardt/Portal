namespace Markwardt.Portal;

/// <summary>
/// The values set in the admin screens.
/// </summary>
internal interface ISettingsStore
{
    /// <summary>Reads a value, or <see langword="null" /> when none was saved.</summary>
    Task<string?> Get(string name, CancellationToken cancellation = default);

    /// <summary>Saves a value; <see langword="null" /> removes it.</summary>
    Task Set(string name, string? value, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class SettingsStore(IDatabase database) : ISettingsStore
{
    /// <inheritdoc />
    public Task<string?> Get(string name, CancellationToken cancellation = default)
        => database.Scalar<string>("SELECT value FROM settings WHERE name = $name", [("$name", name)], cancellation);

    /// <inheritdoc />
    public async Task Set(string name, string? value, CancellationToken cancellation = default)
        => await database.Execute(
            value is null ? "DELETE FROM settings WHERE name = $name" : "INSERT INTO settings(name, value) VALUES($name, $value) ON CONFLICT(name) DO UPDATE SET value = excluded.value",
            [("$name", name), ("$value", value)],
            cancellation);
}
