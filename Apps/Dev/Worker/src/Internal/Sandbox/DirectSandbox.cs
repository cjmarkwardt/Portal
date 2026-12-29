namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Everything on this computer without any isolation, for tests and development only.
/// </summary>
/// <param name="options">How the worker was started.</param>
/// <param name="host">This computer.</param>
/// <param name="lfs">Git LFS.</param>
/// <param name="sources">Finds what Setup runs on.</param>
internal sealed class DirectSandbox(WorkerOptions options, IMachine host, ILfs lfs, ISetupSources sources) : ISandbox
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new();

    private readonly SemaphoreSlim setting = new(1, 1);

    /// <inheritdoc />
    public bool IsIsolated => false;

    /// <inheritdoc />
    public async Task<SuiteSpace> Open(SuiteRef suite, CancellationToken cancellation = default)
    {
        SuiteSpace space = new() { Suite = suite, Machine = host, Root = Path.Combine(Path.GetFullPath(suite.Location), "data"), Gate = gates.GetOrAdd(suite.Id, _ => new SemaphoreSlim(1, 1)) };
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
    public async Task<CommandResult> Run(ActionRun run, CancellationToken cancellation = default)
    {
        if (await Prepare(run, cancellation) is { } problem)
        {
            return new CommandResult { ExitCode = 1, Error = $"Setup failed: {problem}" };
        }

        Directory.CreateDirectory(run.Output);
        run.Written?.Invoke("");
        string folder = $"{run.Folder}/{run.Name}";
        string script = run.Script.AsRelativePath();
        Dictionary<string, string> variables = Variables(run.Variables(run.Output), run.Secrets);
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(options.BuildLimit);

        try
        {
            foreach ((string step, string[] arguments) in new (string, string[])[] { ("Restoring packages", ["restore", script]), ("Building", ["build", "--no-restore", script]) })
            {
                run.Step?.Invoke(step);
                CommandResult built = await host.Run(new MachineCommand { Arguments = ["dotnet", .. arguments], Folder = folder, Environment = variables, Written = run.Written }, limit.Token);

                if (!built.IsSuccess)
                {
                    return built;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return new CommandResult { ExitCode = 124, Error = "Restoring and building took too long and were stopped." };
        }

        run.Step?.Invoke("Running");
        return await host.Run(new MachineCommand { Arguments = ["dotnet", "run", "--no-build", script], Folder = folder, Environment = variables, Written = run.Written }, cancellation);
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
        => host.Shell("chmod -R u+w \"$1\" 2>/dev/null; rm -rf \"$1\"", [Path.Combine(Path.GetFullPath(suite.Location), "data")], cancellation);

    /// <inheritdoc />
    public async Task<ResourceUse> Measure(SuiteRef suite, CancellationToken cancellation = default)
    {
        using Process process = Process.GetCurrentProcess();
        TimeSpan before = process.TotalProcessorTime;
        long started = Stopwatch.GetTimestamp();
        await Task.Delay(200, cancellation);
        process.Refresh();
        double percent = (process.TotalProcessorTime - before) / Stopwatch.GetElapsedTime(started) / Environment.ProcessorCount * 100;
        string data = Path.Combine(Path.GetFullPath(suite.Location), "data");
        CommandResult disk = await host.Run(new MachineCommand { Arguments = ["du", "-s", "-B1", data] }, cancellation);
        List<DiskPart> parts = [];

        foreach ((string name, string[] folders) in new (string, string[])[] { ("Repositories and Large Files", ["repos"]), ("Copies", ["copies", "gits", "shared", "prepared", "build"]) })
        {
            CommandResult sizes = await host.Run(new MachineCommand { Arguments = ["sh", "-c", "cd \"$1\" 2>/dev/null && shift && du -s -c -B1 \"$@\" 2>/dev/null | tail -n1", "sh", data, .. folders] }, cancellation);
            parts.Add(new DiskPart { Name = name, Bytes = long.TryParse(sizes.Output.Split('\t')[0], CultureInfo.InvariantCulture, out long size) ? size : 0 });
        }
        return new ResourceUse
        {
            MemoryBytes = process.WorkingSet64,
            MemoryCapacity = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes,
            CpuPercent = Math.Round(percent, 1),
            Cpus = Environment.ProcessorCount,
            DiskBytes = long.TryParse(disk.Output.Split('\t')[0], CultureInfo.InvariantCulture, out long bytes) ? bytes : 0,
            DiskParts = parts,
            DiskCapacity = Directory.Exists(suite.Location) ? new DriveInfo(suite.Location).TotalSize : 0
        };
    }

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
                await host.Shell("mkdir -p \"$2\" && cp -a --reflink=auto \"$1\" \"$2/$3\" && chmod -R u+w \"$2\"", [source.Folder, copy, run.Name], cancellation);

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
                await host.Run(new MachineCommand { Arguments = ["rm", "-rf", copy] }, CancellationToken.None);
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
