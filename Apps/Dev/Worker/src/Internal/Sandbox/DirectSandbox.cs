namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Everything on this computer without any isolation, for tests and development only.
/// </summary>
/// <param name="options">How the worker was started.</param>
/// <param name="host">This computer.</param>
/// <param name="large">Keeps large files.</param>
/// <param name="reader">Finds the Setup script.</param>
internal sealed class DirectSandbox(WorkerOptions options, IMachine host, ILargeFiles large, IActionsReader reader) : ISandbox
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
        await large.Prepare(space, cancellation);
        return space;
    }

    /// <inheritdoc />
    public async Task<IWorkEnvironment> Enter(EnvironmentSpec spec, CancellationToken cancellation = default)
    {
        foreach (UsedFolder used in spec.Uses)
        {
            await host.Shell("if [ \"$(cat \"$2.from\" 2>/dev/null)\" != \"$1\" ] || [ ! -d \"$2\" ]; then chmod -R u+w \"$2\" 2>/dev/null; rm -rf \"$2\"; cp -a --reflink=auto \"$1\" \"$2\" && chmod -R a-w \"$2\" && printf '%s' \"$1\" > \"$2.from\"; fi", [used.Folder, $"{spec.Copy.Root}/{used.Name.AsName()}"], cancellation);
        }

        string? problem = await Prepare(spec.Space, spec.Copy.ProductId, spec.Copy.Name, spec.Copy.Root, [.. spec.Uses.Select(used => used.Name)], cancellation);
        return new DirectEnvironment(spec.Copy.Root, problem);
    }

    /// <inheritdoc />
    public async Task<CommandResult> Run(ActionRun run, CancellationToken cancellation = default)
    {
        if (await Prepare(run.Space, run.ProductId, run.Name, run.Folder, run.Uses, cancellation) is { } problem)
        {
            return new CommandResult { ExitCode = 1, Error = $"Setup failed: {problem}" };
        }

        Directory.CreateDirectory(run.Output);
        run.Written?.Invoke("");
        return await Script($"{run.Folder}/{run.Name}", run.Script, run.Variables(run.Folder, run.Output), run.Secrets, run.Written, cancellation);
    }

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
        CommandResult disk = await host.Run(new MachineCommand { Arguments = ["du", "-s", "-B1", Path.Combine(Path.GetFullPath(suite.Location), "data")] }, cancellation);
        return new ResourceUse
        {
            MemoryBytes = process.WorkingSet64,
            MemoryCapacity = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes,
            CpuPercent = Math.Round(percent, 1),
            Cpus = Environment.ProcessorCount,
            DiskBytes = long.TryParse(disk.Output.Split('\t')[0], CultureInfo.InvariantCulture, out long bytes) ? bytes : 0,
            DiskCapacity = Directory.Exists(suite.Location) ? new DriveInfo(suite.Location).TotalSize : 0
        };
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;

    private async Task<string?> Prepare(SuiteSpace space, string productId, string name, string folder, IReadOnlyList<string> uses, CancellationToken cancellation)
    {
        ActionsFile actions = await reader.Read(host, Path.Combine(folder, name), cancellation);
        return actions.Setup is { } script ? await Setup(space, productId, name, folder, uses, script, cancellation)
            : actions.Problem is { } wrong ? $"actions.json: {wrong}"
            : null;
    }

    // Setup installs on this computer here, so it runs once for each version of the script.
    private async Task<string?> Setup(SuiteSpace space, string productId, string name, string folder, IReadOnlyList<string> uses, string script, CancellationToken cancellation)
    {
        string path = Path.Combine(folder, name, script.AsRelativePath());

        if (!File.Exists(path))
        {
            return null;
        }

        await setting.WaitAsync(cancellation);

        try
        {
            string hash = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(path, cancellation)))[..16];
            string marker = Path.Combine(options.Data, $"setup-{productId.AsId()}-{hash}");

            if (File.Exists(marker))
            {
                return null;
            }

            string copy = space.Build($"setup-{Guid.NewGuid():N}");

            try
            {
                await host.Shell("mkdir -p \"$2\" && cp -a --reflink=auto \"$1\"/. \"$2\"/ && chmod -R u+w \"$2\"", [folder, copy], cancellation);
                ActionRun run = new() { Space = space, JobId = "setup", ProductId = productId, Name = name, Folder = copy, Uses = uses, Script = script, Output = $"{copy}/.output" };
                Directory.CreateDirectory(run.Output);
                CommandResult result = await Script($"{copy}/{name}", script, run.Variables(copy, run.Output), new Dictionary<string, string>(), null, cancellation);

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
        return host.Run(new MachineCommand { Arguments = ["dotnet", "run", "--file", script.AsRelativePath()], Folder = folder, Environment = variables, Written = written }, cancellation);
    }
}
