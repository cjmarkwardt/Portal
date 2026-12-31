namespace Markwardt.Portal.Tests.Integration;

public sealed class UpdateTests
{
    [Fact]
    public async Task AnUpdateIsQueuedAndCheckedByTheNewVersion()
    {
        await using TestPortal portal = await TestPortal.Start(installed: true, modules: Published.Fixtures());
        using Browser admin = await portal.Admin();
        string system = $"{portal.Url}/_portal/admin/system";
        portal.GitHub.Publish(portal.Config.UpdateRepository, "v99.0.0", portal.Executable, PortalInstallation.AssetName);

        Reply queued = await admin.Do($"{system}/update");

        Assert.Equal(("Queued. Restart to apply.", false), (queued.Message, queued.IsError));
        Assert.Equal("99.0.0", (await admin.Read<SystemView>(system)).Queued);
        Assert.Contains("already waiting", (await admin.Post($"{system}/update")).Message);
        await admin.Do($"{system}/cancel");
        Assert.Null((await admin.Read<SystemView>(system)).Queued);
    }

    [Fact]
    public async Task AnUpdateWithAModuleThatNoLongerStartsIsUndone()
    {
        await using TestPortal portal = await TestPortal.Start(installed: true, modules: Published.Fixtures());
        string executable = portal.Services.GetRequiredService<PortalInstallation>().Executable!;
        await portal.Services.GetRequiredService<IAppStore>().SetSetting("fixture", "behavior", "start");

        await portal.Restart(() => Updated(executable));

        // The portal does not run without one of its modules: it ends, and what runs it starts it again.
        await portal.Stopped();
        Assert.Contains("Fixture did not start: ", portal.Services.GetRequiredService<IAppManager>().Failure);
        string pending = await File.ReadAllTextAsync(Beside(executable, "update.pending"));
        Assert.Contains("Fixture did not start: ", pending);
        Assert.Contains("told not to start", pending);

        // The script systemd runs before the next start puts the version before back.
        await portal.Restart(async () =>
        {
            await File.WriteAllTextAsync(Beside(executable, "recover.sh"), Installer.RecoverScript);
            using Process script = Process.Start("/bin/sh", [Beside(executable, "recover.sh")]);
            await script.WaitForExitAsync();
            Assert.Equal("previous", await File.ReadAllTextAsync(executable));

            // The version before is one whose module starts.
            await using SqliteConnection database = new($"Data Source={Path.Combine(portal.Config.DataFolder, "portal.db")};Pooling=false");
            await database.OpenAsync();
            await using SqliteCommand mended = database.CreateCommand();
            mended.CommandText = "DELETE FROM app_settings WHERE app_id = 'fixture' AND name = 'behavior'";
            await mended.ExecuteNonQueryAsync();
        });

        // It says why the update was undone.
        Assert.Contains("Fixture did not start", await portal.Services.GetRequiredService<IPortalUpdater>().Failure());
        IAppManager apps = portal.Services.GetRequiredService<IAppManager>();
        Assert.Equal((true, true, null), (apps.IsRunning("fixture"), apps.IsRunning("open"), apps.Failure));
    }

    [Fact]
    public async Task AnUpdateIsConfirmedOnceTheModulesHaveStarted()
    {
        await using TestPortal portal = await TestPortal.Start(installed: true, modules: Published.Fixtures());
        string executable = portal.Services.GetRequiredService<PortalInstallation>().Executable!;
        string settled = Path.Combine(portal.Config.DataFolder, "apps", "fixture", "data", "settled");
        await Until(async () => File.Exists(settled) && (await File.ReadAllLinesAsync(settled)).Length == 1);

        await portal.Restart(() => Updated(executable));
        await Until(async () => (await File.ReadAllLinesAsync(settled)).Length == 2);

        Assert.False(File.Exists(Beside(executable, "update.pending")));
        Assert.False(File.Exists(Beside(executable, "update.attempted")));
        Assert.Equal(["settled", "settled"], await File.ReadAllLinesAsync(settled));
    }

    [Fact]
    public async Task TheModulesOfAnEarlierPortalKeepTheirSubdomainsAndSettings()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures(), seed: Earlier);
        using Browser admin = await portal.Admin();
        ISettingsStore settings = portal.Services.GetRequiredService<ISettingsStore>();

        ModulesView view = await admin.Read<ModulesView>($"{portal.Url}/_portal/admin/modules");

        Assert.Equal(
            [("fixture", "dev1.portal.test", "Running"), ("open", "chat.portal.test", "Disabled")],
            view.Modules.Select(module => (module.Id, module.Address.Split(':')[0], module.State)));
        Assert.Equal("kept", (await admin.Get($"{portal.AppUrl("dev1")}/")).Body);

        // Those waiting for approval may sign in.
        IUserStore users = portal.Services.GetRequiredService<IUserStore>();
        await Until(async () => (await users.Find("u2"))!.IsActive);
        using Browser waited = await portal.SignedIn("waiting@example.test");
        await Until(async () => await settings.Get("github.token") is null);
    }

    [Fact]
    public async Task WhatIsNoLongerUsedIsTakenOutOfAnEarlierDatabase()
    {
        await using TestPortal portal = await TestPortal.Start(modules: Published.Fixtures(), seed: Earlier);
        Database database = new(Path.Combine(portal.Config.DataFolder, "portal.db"));

        // Sessions are the last to be made over.
        await Until(async () => await database.Scalar<long>("SELECT COUNT(*) FROM pragma_table_info('sessions') WHERE name IN ('parent', 'app_id')") == 0);

        Assert.Equal(0, await database.Scalar<long>("SELECT COUNT(*) FROM pragma_table_info('apps') WHERE name IN ('manifest', 'version', 'bundled')"));
        Assert.Equal(0, await database.Scalar<long>("SELECT COUNT(*) FROM sqlite_master WHERE name = 'role_permissions'"));
        Assert.Equal(0, await database.Scalar<long>("SELECT COUNT(*) FROM pragma_table_info('mail') WHERE name IN ('app_id', 'sender_name', 'sender_address')"));
        Assert.Equal(["of-the-portal"], await database.Query("SELECT id FROM sessions WHERE user_id = 'u1'", row => row.GetString(0)));
        Assert.Equal("dev1", (await portal.Services.GetRequiredService<IAppStore>().Find("fixture"))!.Subdomain);
        using Browser admin = await portal.Admin();
        Assert.Equal("kept", (await admin.Get($"{portal.AppUrl("dev1")}/")).Body);
    }

    [Fact]
    public async Task AnUpdateThatIsUndoneLeavesTheDatabaseAsTheVersionBeforeReadsIt()
    {
        await using TestPortal portal = await TestPortal.Start(installed: true, modules: Published.Fixtures(), seed: async config =>
        {
            await Earlier(config);
            await using SqliteConnection database = new($"Data Source={Path.Combine(config.DataFolder, "portal.db")};Pooling=false");
            await database.OpenAsync();
            await using SqliteCommand failing = database.CreateCommand();
            failing.CommandText = "INSERT INTO app_settings(app_id, name, value) VALUES('fixture', 'behavior', 'start')";
            await failing.ExecuteNonQueryAsync();

            // The first start is that of an update.
            await Updated(Path.Combine(Path.GetDirectoryName(config.DataFolder)!, "Markwardt.Portal"));
        });
        Database after = new(Path.Combine(portal.Config.DataFolder, "portal.db"));

        await portal.Stopped();
        Assert.NotNull(portal.Services.GetRequiredService<IAppManager>().Failure);
        Assert.Equal("0.1.58", await after.Scalar<string>("SELECT version FROM apps WHERE id = 'fixture'"));
        Assert.Equal(1, await after.Scalar<long>("SELECT COUNT(*) FROM sqlite_master WHERE name = 'role_permissions'"));
        Assert.Equal(2, await after.Scalar<long>("SELECT COUNT(*) FROM sessions"));
    }

    // What the portal does once its modules run is not waited for when it starts.
    private static async Task Until(Func<Task<bool>> done)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (!await done())
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), "Waited too long.");
            await Task.Delay(50);
        }
    }

    // The tables of version 0.1.58 that matter here, with what such a portal would have in them.
    private static async Task Earlier(PortalConfig config)
    {
        Directory.CreateDirectory(config.DataFolder);
        await using SqliteConnection database = new($"Data Source={Path.Combine(config.DataFolder, "portal.db")};Pooling=false");
        await database.OpenAsync();
        await using SqliteCommand create = database.CreateCommand();
        create.CommandText = """
            CREATE TABLE users(id TEXT PRIMARY KEY, email TEXT NOT NULL UNIQUE COLLATE NOCASE, password TEXT, disabled INTEGER NOT NULL DEFAULT 0, created INTEGER NOT NULL, name TEXT NOT NULL DEFAULT '', verified INTEGER NOT NULL DEFAULT 0, pending INTEGER NOT NULL DEFAULT 0, signup INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE user_roles(user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, role_id INTEGER NOT NULL REFERENCES roles(id) ON DELETE CASCADE, PRIMARY KEY(user_id, role_id));
            CREATE TABLE roles(id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL UNIQUE COLLATE NOCASE);
            INSERT INTO roles(id, name) VALUES(1, 'Admin'), (2, 'Readers');
            CREATE TABLE apps(id TEXT PRIMARY KEY, repository TEXT NOT NULL, subdomain TEXT NOT NULL UNIQUE COLLATE NOCASE, manifest TEXT NOT NULL, version TEXT NOT NULL, previous_version TEXT, latest_version TEXT, enabled INTEGER NOT NULL DEFAULT 1, sender_name TEXT, sender_address TEXT, sdk_version TEXT, error TEXT, key_hash TEXT, pending_version TEXT, bundled INTEGER NOT NULL DEFAULT 0, source_token TEXT);
            CREATE TABLE app_settings(app_id TEXT NOT NULL REFERENCES apps(id) ON DELETE CASCADE, name TEXT NOT NULL, value TEXT NOT NULL, PRIMARY KEY(app_id, name));
            CREATE TABLE role_permissions(role_id INTEGER NOT NULL REFERENCES roles(id) ON DELETE CASCADE, app_id TEXT NOT NULL REFERENCES apps(id) ON DELETE CASCADE, permission TEXT NOT NULL, PRIMARY KEY(role_id, app_id, permission));
            CREATE TABLE settings(name TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE sessions(id TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, parent TEXT REFERENCES sessions(id) ON DELETE CASCADE, app_id TEXT REFERENCES apps(id) ON DELETE CASCADE, renewed INTEGER NOT NULL);
            CREATE TABLE mail(id INTEGER PRIMARY KEY AUTOINCREMENT, app_id TEXT, sender_name TEXT, sender_address TEXT, recipient TEXT NOT NULL, reply_to TEXT, subject TEXT NOT NULL, text TEXT, html TEXT, status TEXT NOT NULL, attempts INTEGER NOT NULL DEFAULT 0, next_attempt INTEGER NOT NULL, error TEXT, created INTEGER NOT NULL);
            INSERT INTO apps(id, repository, subdomain, manifest, version, bundled) VALUES('fixture', '', 'dev1', '{}', '0.1.58', 1);
            INSERT INTO apps(id, repository, subdomain, manifest, version, enabled, bundled) VALUES('open', '', 'chat', '{}', '0.1.58', 0, 1);
            INSERT INTO apps(id, repository, subdomain, manifest, version) VALUES('sample', 'owner/sample', 'sample', '{}', '1.0.0');
            INSERT INTO app_settings(app_id, name, value) VALUES('fixture', 'word', 'kept');
            INSERT INTO role_permissions(role_id, app_id, permission) VALUES(2, 'fixture', 'access');
            INSERT INTO settings(name, value) VALUES('github.token', 'secret');
            INSERT INTO users(id, email, password, created) VALUES('u1', 'u1@example.test', 'hash', 0);
            INSERT INTO users(id, email, password, created, disabled, pending) VALUES('u2', 'waiting@example.test', $waiting, 0, 1, 1);
            INSERT INTO user_roles(user_id, role_id) VALUES('u1', 2);
            INSERT INTO sessions(id, user_id, renewed) VALUES('of-the-portal', 'u1', 9999999999);
            INSERT INTO sessions(id, user_id, parent, app_id, renewed) VALUES('of-a-module', 'u1', 'of-the-portal', 'fixture', 9999999999);
            """;
        create.Parameters.AddWithValue("$waiting", new Passwords().Hash("correct horse battery"));
        await create.ExecuteNonQueryAsync();
    }

    // Leaves things as they are once an update is put in place and the script has seen the new version start.
    private static async Task Updated(string executable)
    {
        await File.WriteAllTextAsync($"{executable}.previous", "previous");
        await File.WriteAllTextAsync(Beside(executable, "update.pending"), "99.0.0");
        await File.WriteAllTextAsync(Beside(executable, "update.attempted"), string.Empty);
    }

    private static string Beside(string executable, string name)
        => Path.Combine(Path.GetDirectoryName(executable)!, name);
}
