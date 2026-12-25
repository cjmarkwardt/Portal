namespace Markwardt.Portal;

/// <summary>
/// The stored apps.
/// </summary>
internal interface IAppStore
{
    /// <summary>Lists the apps by name.</summary>
    Task<IReadOnlyList<AppRecord>> List(CancellationToken cancellation = default);

    /// <summary>Finds an app.</summary>
    Task<AppRecord?> Find(string id, CancellationToken cancellation = default);

    /// <summary>Finds the app of a subdomain.</summary>
    Task<AppRecord?> FindBySubdomain(string subdomain, CancellationToken cancellation = default);

    /// <summary>Finds the app a key was given to.</summary>
    Task<AppRecord?> FindByKey(string key, CancellationToken cancellation = default);

    /// <summary>Adds or saves an app.</summary>
    Task Save(AppRecord app, CancellationToken cancellation = default);

    /// <summary>Saves the key the app is being started with.</summary>
    Task SetKey(string id, string key, CancellationToken cancellation = default);

    /// <summary>Removes an app with its settings, grants and sessions.</summary>
    Task Delete(string id, CancellationToken cancellation = default);

    /// <summary>Reads the settings the administrator filled in.</summary>
    Task<IReadOnlyDictionary<string, string>> Settings(string id, CancellationToken cancellation = default);

    /// <summary>Saves a setting; <see langword="null" /> returns it to its default.</summary>
    Task SetSetting(string id, string name, string? value, CancellationToken cancellation = default);

    /// <summary>Removes the grants of permissions an app no longer offers.</summary>
    Task KeepGrants(string id, IReadOnlyCollection<string> permissions, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AppStore(IDatabase database) : IAppStore
{
    private readonly string columns = "SELECT manifest, repository, subdomain, version, previous_version, latest_version, enabled, sender_name, sender_address, sdk_version, error FROM apps";

    /// <inheritdoc />
    public async Task<IReadOnlyList<AppRecord>> List(CancellationToken cancellation = default)
        => [.. (await database.Query(columns, Read, cancellation: cancellation)).OrderBy(app => app.Manifest.Name, StringComparer.OrdinalIgnoreCase)];

    /// <inheritdoc />
    public async Task<AppRecord?> Find(string id, CancellationToken cancellation = default)
        => (await database.Query($"{columns} WHERE id = $id", Read, [("$id", id)], cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task<AppRecord?> FindBySubdomain(string subdomain, CancellationToken cancellation = default)
        => (await database.Query($"{columns} WHERE subdomain = $subdomain", Read, [("$subdomain", subdomain)], cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task<AppRecord?> FindByKey(string key, CancellationToken cancellation = default)
        => (await database.Query($"{columns} WHERE key_hash = $hash", Read, [("$hash", Secrets.Hash(key))], cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task Save(AppRecord app, CancellationToken cancellation = default)
        => await database.Execute(
            """
            INSERT INTO apps(id, manifest, repository, subdomain, version, previous_version, latest_version, enabled, sender_name, sender_address, sdk_version, error)
            VALUES($id, $manifest, $repository, $subdomain, $version, $previous, $latest, $enabled, $senderName, $senderAddress, $sdk, $error)
            ON CONFLICT(id) DO UPDATE SET manifest = excluded.manifest, repository = excluded.repository, subdomain = excluded.subdomain, version = excluded.version,
                previous_version = excluded.previous_version, latest_version = excluded.latest_version, enabled = excluded.enabled, sender_name = excluded.sender_name,
                sender_address = excluded.sender_address, sdk_version = excluded.sdk_version, error = excluded.error
            """,
            [
                ("$id", app.Id), ("$manifest", JsonSerializer.Serialize(app.Manifest, PortalProtocol.Json)), ("$repository", app.Repository), ("$subdomain", app.Subdomain),
                ("$version", app.Version), ("$previous", app.PreviousVersion), ("$latest", app.LatestVersion), ("$enabled", app.IsEnabled),
                ("$senderName", app.SenderName), ("$senderAddress", app.SenderAddress), ("$sdk", app.SdkVersion), ("$error", app.Error),
            ],
            cancellation);

    /// <inheritdoc />
    public async Task SetKey(string id, string key, CancellationToken cancellation = default)
        => await database.Execute("UPDATE apps SET key_hash = $hash WHERE id = $id", [("$id", id), ("$hash", Secrets.Hash(key))], cancellation);

    /// <inheritdoc />
    public async Task Delete(string id, CancellationToken cancellation = default)
        => await database.Execute("DELETE FROM apps WHERE id = $id", [("$id", id)], cancellation);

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

    /// <inheritdoc />
    public async Task KeepGrants(string id, IReadOnlyCollection<string> permissions, CancellationToken cancellation = default)
    {
        IReadOnlyList<string> granted = await database.Query("SELECT DISTINCT permission FROM role_permissions WHERE app_id = $id", row => row.GetString(0), [("$id", id)], cancellation);
        foreach (string gone in granted.Where(permission => permission != Grant.Access && !permissions.Contains(permission)))
        {
            await database.Execute("DELETE FROM role_permissions WHERE app_id = $id AND permission = $permission", [("$id", id), ("$permission", gone)], cancellation);
        }
    }

    private AppRecord Read(SqliteDataReader row)
    {
        string? Text(int column) => row.IsDBNull(column) ? null : row.GetString(column);
        return new AppRecord
        {
            Manifest = JsonSerializer.Deserialize<PortalManifest>(row.GetString(0), PortalProtocol.Json)!,
            Repository = row.GetString(1),
            Subdomain = row.GetString(2),
            Version = row.GetString(3),
            PreviousVersion = Text(4),
            LatestVersion = Text(5),
            IsEnabled = row.GetBoolean(6),
            SenderName = Text(7),
            SenderAddress = Text(8),
            SdkVersion = Text(9),
            Error = Text(10),
        };
    }
}
