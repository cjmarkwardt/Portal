namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Everything on this computer without any isolation, for tests and development only.
/// </summary>
/// <param name="options">How the worker was started.</param>
/// <param name="host">This computer.</param>
/// <param name="lfs">Git LFS.</param>
/// <param name="sources">Finds what Setup runs on.</param>
/// <param name="setups">Puts that in place.</param>
/// <param name="disk">The suites' folders.</param>
internal sealed class DirectSandbox(WorkerOptions options, IMachine host, ILfs lfs, ISetupSources sources, ISetupFolders setups, ISuiteDisk disk) : ISandbox
{
    private readonly SemaphoreSlim setting = new(1, 1);

    /// <inheritdoc />
    public bool IsIsolated => false;

    /// <inheritdoc />
    public async Task<SuiteSpace> Open(SuiteRef suite, CancellationToken cancellation = default)
    {
        SuiteSpace space = disk.Space(suite);
        Directory.CreateDirectory(space.Root);
        await lfs.Prepare(space, cancellation);
        return space;
    }

    /// <inheritdoc />
    public async Task<IWorkEnvironment> Enter(EnvironmentSpec spec, CancellationToken cancellation = default)
    {
        foreach (UsedFolder used in spec.Uses)
        {
            await host.Shell("if [ \"$(cat \"$2.from\" 2>/dev/null)\" != \"$1\" ] || [ ! -d \"$2\" ]; then chmod -R u+w \"$2\" 2>/dev/null; rm -rf \"$2\"; cp -a --reflink=auto \"$1\" \"$2\" && chmod -R a-w \"$2\" && printf '%s' \"$1\" > \"$2.from\"; fi", [used.Folder, $"{spec.Copy.Root}/{used.Name.AsName()}"], cancellation);
        }

        ActionRun setup = new() { Space = spec.Space, JobId = "setup", ProductId = spec.Copy.ProductId, Name = spec.Copy.Name, Folder = spec.Copy.Root, Uses = spec.Uses, Script = "", Output = "", ChangeId = spec.Copy.ChangeId, LineId = spec.Copy.LineId };
        string? problem = await Prepare(setup, cancellation);
        return new DirectEnvironment(spec.Copy.Root, problem);
    }

    /// <inheritdoc />
    public async Task<IWorkEnvironment> Browse(SuiteSpace space, string key, IReadOnlyList<UsedFolder> folders, CancellationToken cancellation = default)
    {
        string root = space.Build(key);
        await host.Shell("rm -rf \"$1\" && mkdir -p \"$1\"", [root], cancellation);
        foreach (UsedFolder folder in folders)
        {
            await host.Shell("ln -s \"$1\" \"$2\"", [folder.Folder, $"{root}/{folder.Name}"], cancellation);
        }

        return new BrowsedFolder(root, root, () => host.Shell("rm -rf \"$1\"", [root], CancellationToken.None));
    }

    /// <inheritdoc />
    public async Task<CommandResult> Run(ActionRun run, CancellationToken cancellation = default)
    {
        if (!run.IsDeploy && await Prepare(run, cancellation) is { } problem)
        {
            return new CommandResult { ExitCode = 1, Error = $"Setup failed: {problem}" };
        }

        Directory.CreateDirectory(run.Output);
        run.Written?.Invoke("");
        string folder = $"{run.Folder}/{run.Name}";
        string script = run.Script.AsRelativePath();

        // A Deploy is built where its script is, so that nothing in the folder it runs in tells the SDK anything.
        string source = run.IsDeploy ? $"{run.Folder}/{run.Uses[0].Name}" : folder;
        string built = $"{run.Folder}-deploy";
        string[] output = run.IsDeploy ? ["--output", built] : [];
        Dictionary<string, string> variables = Variables(run.Variables(run.Output), run.Secrets);
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(options.BuildLimit);

        try
        {
            foreach ((string step, string[] arguments) in new (string, string[])[] { ("Restoring packages", ["restore", script]), ("Building", ["build", "--no-restore", .. output, script]) })
            {
                run.Step?.Invoke(step);
                CommandResult compiled = await host.Run(new MachineCommand { Arguments = ["dotnet", .. arguments], Folder = source, Environment = variables, Written = run.Written }, limit.Token);

                if (!compiled.IsSuccess)
                {
                    return compiled;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return new CommandResult { ExitCode = 124, Error = "Restoring and building took too long and were stopped." };
        }

        run.Step?.Invoke("Running");
        string[] start = run.IsDeploy
            ? [$"{Directory.GetFiles(built, "*.runtimeconfig.json").Single()[..^".runtimeconfig.json".Length]}.dll"]
            : ["run", "--no-build", script];

        try
        {
            return await host.Run(new MachineCommand { Arguments = ["dotnet", .. start], Folder = folder, Environment = variables, Written = run.Written }, cancellation);
        }
        finally
        {
            if (Directory.Exists(built))
            {
                Directory.Delete(built, true);
            }
        }
    }

    /// <inheritdoc />
    public Task<double> Fill(SuiteSpace space, CancellationToken cancellation = default)
        => Task.FromResult(0d);

    /// <inheritdoc />
    public Task Tidy(SuiteSpace space, IReadOnlyList<SetupUse> uses, CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <inheritdoc />
    public Task Remove(SuiteSpace space, string changeId, CancellationToken cancellation = default)
        => Task.CompletedTask;

    /// <inheritdoc />
    public Task RemoveProduct(SuiteSpace space, string productId, CancellationToken cancellation = default)
        => host.Shell("rm -f \"$1\"/setup-\"$2\"-*", [options.Data, productId.AsId()], cancellation);

    /// <inheritdoc />
    public Task Delete(SuiteRef suite, CancellationToken cancellation = default)
        => disk.Delete(suite, cancellation);

    /// <inheritdoc />
    public Task<long> DiskUsed(SuiteRef suite, CancellationToken cancellation = default)
        => disk.Used(suite, cancellation);

    /// <inheritdoc />
    public Task<ResourceUse> Measure(SuiteRef suite, CancellationToken cancellation = default)
        => disk.Measure(suite, cancellation);

    /// <inheritdoc />
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;

    // Setup installs on this computer here, so it runs once for each version of the script.
    private async Task<string?> Prepare(ActionRun run, CancellationToken cancellation)
    {
        SetupSource source = await sources.Find(run, cancellation);

        if (source.Script is not { } script)
        {
            return source.Problem;
        }

        await setting.WaitAsync(cancellation);

        try
        {
            string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source.Content + source.ChangeId)))[..16];
            string marker = Path.Combine(options.Data, $"setup-{run.ProductId.AsId()}-{hash}");

            if (File.Exists(marker))
            {
                return null;
            }

            string copy = run.Space.Build($"setup-{Guid.NewGuid():N}");

            try
            {
                await setups.Fill(run, source, copy, cancellation);

                foreach (UsedFolder used in run.Uses)
                {
                    await host.Shell("cp -a --reflink=auto \"$1\" \"$2\" && chmod -R u+w \"$2\"", [used.Folder, $"{copy}/{used.Name.AsName()}"], cancellation);
                }

                ActionRun setup = run with { Folder = copy, Script = script, Output = $"{copy}/.output" };
                Directory.CreateDirectory(setup.Output);
                CommandResult result = await Script($"{copy}/{run.Name}", script, setup.Variables(setup.Output), new Dictionary<string, string>(), null, cancellation);

                if (!result.IsSuccess)
                {
                    return result.Tail;
                }

                await File.WriteAllTextAsync(marker, "", cancellation);
                return null;
            }
            finally
            {
                await setups.Remove(run.Space, copy);
            }
        }
        finally
        {
            setting.Release();
        }
    }

    private Task<CommandResult> Script(string folder, string script, Dictionary<string, string> variables, IReadOnlyDictionary<string, string> secrets, Action<string>? written, CancellationToken cancellation)
        => host.Run(new MachineCommand { Arguments = ["dotnet", "run", "--file", script.AsRelativePath()], Folder = folder, Environment = Variables(variables, secrets), Written = written }, cancellation);

    private Dictionary<string, string> Variables(Dictionary<string, string> variables, IReadOnlyDictionary<string, string> secrets)
    {
        foreach (KeyValuePair<string, string> secret in secrets)
        {
            variables[secret.Key] = secret.Value;
        }

        // A build server left behind would keep the output open and outlive the run.
        variables["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
        variables["MSBUILDDISABLENODEREUSE"] = "1";
        variables["UseSharedCompilation"] = "false";
        variables["DOTNET_NOLOGO"] = "1";
        variables["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        return variables;
    }
}
