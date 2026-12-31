namespace Markwardt.Portal;

/// <summary>
/// The stored state of the portal's modules. The database may hold rows of modules this portal does not come with,
/// left by an earlier one, which count only for the subdomain they hold.
/// </summary>
internal interface IAppStore
{
    /// <summary>Lists the modules by name.</summary>
    Task<IReadOnlyList<AppRecord>> List(CancellationToken cancellation = default);

    /// <summary>Finds a module.</summary>
    Task<AppRecord?> Find(string id, CancellationToken cancellation = default);

    /// <summary>Finds the module of a subdomain, its own or one it had and no other was given since.</summary>
    Task<AppRecord?> FindBySubdomain(string subdomain, CancellationToken cancellation = default);

    /// <summary>Adds the modules the database does not have yet, each on the subdomain of its identifier when that is free.</summary>
    /// <param name="version">The version of the portal.</param>
    /// <param name="reserved">The subdomain of the portal itself.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The identifiers of those added.</returns>
    Task<IReadOnlyList<string>> Register(string version, string reserved, CancellationToken cancellation = default);

    /// <summary>Saves whether a module is enabled and what last went wrong.</summary>
    Task Save(AppRecord app, CancellationToken cancellation = default);

    /// <summary>Tells whether another module has a subdomain as its own.</summary>
    Task<bool> IsTaken(string subdomain, string id, CancellationToken cancellation = default);

    /// <summary>Gives a module a subdomain. The one it had keeps answering for it until another is given that one.</summary>
    Task Move(string id, string subdomain, CancellationToken cancellation = default);

    /// <summary>Reads the settings the administrator filled in.</summary>
    Task<IReadOnlyDictionary<string, string>> Settings(string id, CancellationToken cancellation = default);

    /// <summary>Saves a setting; <see langword="null" /> returns it to its default.</summary>
    Task SetSetting(string id, string name, string? value, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AppStore(IDatabase database, IModuleCatalog catalog) : IAppStore
{
    private readonly string columns = "SELECT id, subdomain, enabled, error FROM apps";

    /// <inheritdoc />
    public async Task<IReadOnlyList<AppRecord>> List(CancellationToken cancellation = default)
        => [.. (await database.Query(columns, Read, cancellation: cancellation)).OfType<AppRecord>().OrderBy(app => app.Manifest.Name, StringComparer.OrdinalIgnoreCase)];

    /// <inheritdoc />
    public async Task<AppRecord?> Find(string id, CancellationToken cancellation = default)
        => (await database.Query($"{columns} WHERE id = $id", Read, [("$id", id)], cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task<AppRecord?> FindBySubdomain(string subdomain, CancellationToken cancellation = default)
        => (await database.Query($"{columns} WHERE subdomain = $subdomain", Read, [("$subdomain", subdomain)], cancellation)).OfType<AppRecord>().FirstOrDefault()
            ?? (await database.Query($"{columns} WHERE id = (SELECT app_id FROM app_addresses WHERE subdomain = $subdomain)", Read, [("$subdomain", subdomain)], cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> Register(string version, string reserved, CancellationToken cancellation = default)
    {
        List<string> added = [];
        foreach (BuiltInModule module in catalog.Modules)
        {
            if (await database.Scalar<long>("SELECT COUNT(*) FROM apps WHERE id = $id", [("$id", module.Id)], cancellation) > 0)
            {
                continue;
            }

            string subdomain = module.Id;
            for (int number = 2; subdomain == reserved || await IsTaken(subdomain, module.Id, cancellation); number++)
            {
                subdomain = $"{module.Id}-{number}";
            }

            // The columns of earlier portals that have no default are filled as such a portal would.
            await database.Execute(
                "INSERT INTO apps(id, manifest, repository, subdomain, version, bundled) VALUES($id, $manifest, '', $subdomain, $version, 1)",
                [("$id", module.Id), ("$manifest", JsonSerializer.Serialize(module.Manifest, PortalProtocol.Json)), ("$subdomain", subdomain), ("$version", version)],
                cancellation);
            added.Add(module.Id);
        }

        return added;
    }

    /// <inheritdoc />
    public async Task Save(AppRecord app, CancellationToken cancellation = default)
        => await database.Execute(
            "UPDATE apps SET enabled = $enabled, error = $error WHERE id = $id",
            [("$id", app.Id), ("$enabled", app.IsEnabled), ("$error", app.Error)],
            cancellation);

    /// <inheritdoc />
    public async Task<bool> IsTaken(string subdomain, string id, CancellationToken cancellation = default)
        => await database.Scalar<long>("SELECT COUNT(*) FROM apps WHERE subdomain = $subdomain AND id <> $id", [("$subdomain", subdomain), ("$id", id)], cancellation) > 0;

    /// <inheritdoc />
    public async Task Move(string id, string subdomain, CancellationToken cancellation = default)
    {
        IReadOnlyList<(string Name, object? Value)> parameters = [("$id", id), ("$subdomain", subdomain)];
        await database.Batch(
            [
                ("INSERT OR REPLACE INTO app_addresses(subdomain, app_id) SELECT subdomain, id FROM apps WHERE id = $id AND subdomain <> $subdomain", parameters),
                ("DELETE FROM app_addresses WHERE subdomain = $subdomain", parameters),
                ("UPDATE apps SET subdomain = $subdomain WHERE id = $id", parameters),
            ],
            cancellation);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, string>> Settings(string id, CancellationToken cancellation = default)
        => (await database.Query("SELECT name, value FROM app_settings WHERE app_id = $id", row => KeyValuePair.Create(row.GetString(0), row.GetString(1)), [("$id", id)], cancellation))
            .ToDictionary(StringComparer.Ordinal);

    /// <inheritdoc />
    public async Task SetSetting(string id, string name, string? value, CancellationToken cancellation = default)
        => await database.Execute(
            value is null
                ? "DELETE FROM app_settings WHERE app_id = $id AND name = $name"
                : "INSERT INTO app_settings(app_id, name, value) VALUES($id, $name, $value) ON CONFLICT(app_id, name) DO UPDATE SET value = excluded.value",
            [("$id", id), ("$name", name), ("$value", value)],
            cancellation);

    private AppRecord? Read(SqliteDataReader row)
        => catalog.Find(row.GetString(0)) is { } module
            ? new AppRecord { Manifest = module.Manifest, Subdomain = row.GetString(1), IsEnabled = row.GetBoolean(2), Error = row.IsDBNull(3) ? null : row.GetString(3) }
            : null;
}
