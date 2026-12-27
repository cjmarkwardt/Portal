namespace Markwardt.Portal;

/// <summary>
/// The commands of the executable.
/// </summary>
internal sealed class Cli(TextReader input, TextWriter output, bool interactive)
{
    private readonly string usage = """
        Usage:
          Markwardt.Portal [serve] [--config <file>]           Run the portal.
          Markwardt.Portal admin <email> [--config <file>]     Create an administrator, or reset one's password.
          Markwardt.Portal install --domain <domain> [--port <n>] [--local-port <n>] [--subdomain <name>]
                                   [--config <file>] [--install-folder <folder>] [--unit-folder <folder>]
                                   [--unit-name <name>]
          Markwardt.Portal check <file>                        Test-load modules (used by the portal itself).
          Markwardt.Portal version
        """;

    /// <summary>Runs a command and returns the exit code.</summary>
    public async Task<int> Run(IReadOnlyList<string> arguments, CancellationToken cancellation = default)
    {
        try
        {
            string command = arguments.Count > 0 && !arguments[0].StartsWith('-') ? arguments[0] : "serve";
            Dictionary<string, string> options = [];
            List<string> values = [];
            for (int index = arguments.Count > 0 && arguments[0] == command ? 1 : 0; index < arguments.Count; index++)
            {
                if (arguments[index].StartsWith("--", StringComparison.Ordinal) && index + 1 < arguments.Count)
                {
                    options[arguments[index][2..]] = arguments[++index];
                }
                else
                {
                    values.Add(arguments[index]);
                }
            }

            string configPath = Path.GetFullPath(options.GetValueOrDefault("config") ?? PortalConfig.DefaultPath);
            switch (command)
            {
                case "serve" when values.Count == 0:
                    await Serve(configPath, cancellation);
                    return 0;
                case "admin" when values.Count == 1:
                    await Admin(await PortalConfig.Load(configPath, cancellation), values[0], cancellation);
                    return 0;
                case "install" when values.Count == 0:
                    await Install(configPath, options, cancellation);
                    return 0;
                case "check" when values.Count == 1:
                    await Check(values[0], cancellation);
                    return 0;
                case "version" when values.Count == 0:
                    await output.WriteLineAsync(PortalInstallation.Current().Version);
                    return 0;
                default:
                    await output.WriteLineAsync(usage);
                    return 2;
            }
        }
        catch (Exception exception) when (exception is PortalException or FormatException or IOException or UnauthorizedAccessException or JsonException)
        {
            await output.WriteLineAsync($"Error: {exception.Message}");
            return 1;
        }
    }

    private async Task Serve(string configPath, CancellationToken cancellation)
    {
        // Under systemd a restart is ending the process; otherwise the portal is put together again in this one.
        bool supervised = System.Environment.GetEnvironmentVariable(Installer.SupervisedVariable) is not null;
        bool again = true;
        while (again)
        {
            await using WebApplication app = await PortalServer.Build(await PortalConfig.Load(configPath, cancellation), cancellation: cancellation);
            IPortalUpdater updater = app.Services.GetRequiredService<IPortalUpdater>();
            IRestart restart = app.Services.GetRequiredService<IRestart>();
            // Running disposes the app, so nothing is asked of it afterwards.
            await app.RunAsync(cancellation);

            // The new version takes the file's place only now that this one has stopped; systemd then starts it.
            again = !updater.Apply() && !supervised && restart.IsRequested;
        }
    }

    private async Task Check(string request, CancellationToken cancellation)
    {
        ModuleToCheck[] modules = JsonSerializer.Deserialize<ModuleToCheck[]>(await File.ReadAllTextAsync(request, cancellation), PortalProtocol.Json)!;
        ModuleChecker checker = new(new ModuleLoader(new ModuleFile()));
        IReadOnlyList<ModuleProblem> problems = await checker.Check(modules, cancellation);
        await output.WriteLineAsync($"\n{ModuleCheck.Marker}{JsonSerializer.Serialize(problems, PortalProtocol.Json)}");
    }

    private async Task Admin(PortalConfig config, string email, CancellationToken cancellation)
    {
        string password = await ReadPassword($"Password for {email} (at least 12 characters): ", cancellation);
        if (interactive && password != await ReadPassword("The same again: ", cancellation))
        {
            throw new PortalException("The two passwords differ.");
        }

        Database database = new(Path.Combine(config.DataFolder, "portal.db"));
        await database.Initialize(cancellation);
        SettingsStore settings = new(database);
        AccountService accounts = new(
            new UserStore(database, TimeProvider.System),
            new RoleStore(database),
            new SessionStore(database, TimeProvider.System),
            new TokenStore(database, TimeProvider.System),
            new EmailChangeStore(database, TimeProvider.System),
            new InviteStore(database, TimeProvider.System),
            new AccountGate(),
            new Passwords(),
            new LoginThrottle(TimeProvider.System),
            new MailService(new MailStore(database, TimeProvider.System), settings, new MailTransport(), Microsoft.Extensions.Logging.Abstractions.NullLogger<MailService>.Instance),
            new ConnectionRegistry(),
            settings,
            config);
        await accounts.MakeAdmin(email, password, cancellation);
        await output.WriteLineAsync($"{email} is an administrator. Sign in at {config.PortalUrl}.");
    }

    private async Task Install(string configPath, Dictionary<string, string> options, CancellationToken cancellation)
    {
        string executable = PortalInstallation.Current().Executable
            ?? throw new PortalException($"Run install from the released {PortalInstallation.AssetName} executable.");
        if (!File.Exists(configPath))
        {
            if (!options.TryGetValue("domain", out string? domain))
            {
                throw new PortalException("There is no config yet: give --domain.");
            }

            Dictionary<string, object> written = new()
            {
                ["domain"] = domain,
                ["portalSubdomain"] = options.GetValueOrDefault("subdomain", "portal"),
                ["port"] = int.Parse(options.GetValueOrDefault("port", "5080"), CultureInfo.InvariantCulture),
                ["localPort"] = int.Parse(options.GetValueOrDefault("local-port", "5081"), CultureInfo.InvariantCulture),
                ["scheme"] = "https",
                ["clientIpHeader"] = "CF-Connecting-IP",
            };
            if (options.TryGetValue("unit-folder", out string? units))
            {
                written["unitFolder"] = units;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
            await File.WriteAllTextAsync(configPath, JsonSerializer.Serialize(written, new JsonSerializerOptions { WriteIndented = true }), cancellation);
        }

        PortalConfig config = await PortalConfig.Load(configPath, cancellation);
        if (options.TryGetValue("unit-folder", out string? folder))
        {
            config = config with { UnitFolder = Path.GetFullPath(folder) };
        }

        string installFolder = Path.GetFullPath(options.GetValueOrDefault("install-folder")
            ?? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".local", "opt", "portal"));
        await new Installer(new CommandRunner(), output).Install(executable, config, configPath, installFolder, options.GetValueOrDefault("unit-name", "portal.service"), cancellation);
    }

    private async Task<string> ReadPassword(string prompt, CancellationToken cancellation)
    {
        if (!interactive)
        {
            return await input.ReadLineAsync(cancellation) ?? throw new PortalException("No password was given.");
        }

        await output.WriteAsync(prompt);
        StringBuilder typed = new();
        while (Console.ReadKey(intercept: true) is { Key: not ConsoleKey.Enter } key)
        {
            if (key.Key == ConsoleKey.Backspace)
            {
                typed.Length = Math.Max(0, typed.Length - 1);
            }
            else if (!char.IsControl(key.KeyChar))
            {
                typed.Append(key.KeyChar);
            }
        }

        await output.WriteLineAsync();
        return typed.ToString();
    }
}
