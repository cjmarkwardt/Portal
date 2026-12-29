namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// One virtual machine for all of Dev, and in it a rootless container for each change and for each run.
/// </summary>
/// <param name="options">How the worker was started.</param>
/// <param name="incus">The virtual machine.</param>
/// <param name="images">The images of containers.</param>
/// <param name="host">This computer.</param>
/// <param name="lfs">Git LFS.</param>
/// <param name="resources">The limits of the machine.</param>
internal sealed class IncusSandbox(WorkerOptions options, IIncus incus, IContainerImages images, IMachine host, ILfs lfs, IResources resources) : ISandbox
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new();

    private readonly ConcurrentDictionary<string, IncusEnvironment> entered = new();

    /// <inheritdoc />
    // The AI's commands running now, which the next one gives way to when memory is short.
    private int commands;

    public bool IsIsolated => true;

    /// <inheritdoc />
    public async Task<SuiteSpace> Open(SuiteRef suite, CancellationToken cancellation = default)
    {
        await incus.Ensure(null, cancellation);
        string root = await incus.Attach(suite, cancellation);
        SuiteSpace space = new() { Suite = suite, Machine = incus.Machine, Root = root, Gate = gates.GetOrAdd(suite.Id, _ => new SemaphoreSlim(1, 1)) };
        await lfs.Prepare(space, cancellation);
        return space;
    }

    /// <inheritdoc />
    public async Task<IWorkEnvironment> Enter(EnvironmentSpec spec, CancellationToken cancellation = default)
    {
        SuiteSpace space = spec.Space;
        IMachine machine = space.Machine;
        ActionRun setup = new() { Space = space, JobId = "setup", ProductId = spec.Copy.ProductId, Name = spec.Copy.Name, Folder = spec.Copy.Root, Uses = [.. spec.Uses.Select(used => used.Name)], Script = "", Output = "" };
        List<string> mounts = ["-v", $"{spec.Copy.Root}:/work"];

        foreach (UsedFolder used in spec.Uses)
        {
            mounts.AddRange(["-v", $"{used.Folder}:/work/{used.Name.AsName()}:ro"]);
        }

        // Folders the used ones are mounted on, made by this worker's user rather than by the container.
        await machine.Must(new MachineCommand { Arguments = ["sh", "-c", "cd \"$1\" && shift && for name in \"$@\"; do mkdir -p \"$name\"; done", "sh", spec.Copy.Root, .. spec.Uses.Select(used => used.Name)] }, cancellation);
        (string image, string? problem) = await images.Product(setup, cancellation);
        string key = Short($"{space.Suite.Id}/{spec.Copy.ChangeId}");
        string container = $"devc-{key}";
        // What one piece of work takes too much of fails alone, rather than the machine with all of them.
        string ceiling = $"{Ceiling()}m";
        string specification = Short(string.Join('\n', [image, ceiling, .. mounts]));
        CommandResult kept = await machine.Run(new MachineCommand { Arguments = ["sh", "-c", "[ \"$(podman inspect -f '{{index .Config.Labels \"dev.spec\"}}' \"$1\" 2>/dev/null)\" = \"$2\" ] && podman start \"$1\" >/dev/null", "sh", container, specification] }, cancellation);

        if (!kept.IsSuccess)
        {
            await machine.Run(new MachineCommand { Arguments = ["podman", "rm", "-f", container] }, cancellation);
            await machine.Must(new MachineCommand { Arguments = ["podman", "run", "-d", "--init", "--name", container, "--label", $"dev.spec={specification}", "--label", $"dev.suite={space.Suite.Id}", "--memory", ceiling, .. mounts, "-w", "/work", image, "sleep", "infinity"] }, cancellation);
        }

        string standard = await images.Base(machine, cancellation);
        string server = $"devf-{key}";
        await machine.Run(new MachineCommand { Arguments = ["podman", "rm", "-f", server] }, cancellation);
        FileMount mount = new(Path.Combine(Path.GetFullPath(options.Data), "mounts", Short(space.Suite.Id), spec.Copy.ChangeId.AsId()), host);
        await mount.Open(machine.Start(new MachineCommand { Arguments = ["podman", "run", "--rm", "-i", "--network", "none", "--name", server, "--label", $"dev.suite={space.Suite.Id}", .. mounts, standard, "/usr/lib/openssh/sftp-server"] }), cancellation);
        IncusEnvironment environment = new(machine, mount, incus, container, server, problem, Hold, Running);
        entered[key] = environment;
        return environment;
    }

    /// <inheritdoc />
    private long Ceiling()
        => Math.Max(2048, resources.Effective.VmMemoryGb * 1024L * 3 / 4);

    // The memory, in kilobytes, a new command waits to see free; none when it would wait for nobody.
    private long Hold()
        => Volatile.Read(ref commands) == 0 ? 0 : Math.Min(1024L * 1024, resources.Effective.VmMemoryGb * 1024L * 1024 / 8);

    private void Running(Process command)
    {
        Interlocked.Increment(ref commands);
        _ = command.WaitForExitAsync().ContinueWith(_ => Interlocked.Decrement(ref commands), TaskScheduler.Default);
    }

    public async Task<CommandResult> Run(ActionRun run, CancellationToken cancellation = default)
    {
        IMachine machine = run.Space.Machine;
        (string image, string? problem) = await images.Product(run, cancellation);

        if (problem is not null)
        {
            return new CommandResult { ExitCode = 1, Error = $"Setup failed: {problem}" };
        }

        string name = $"devr-{Short($"{run.Space.Suite.Id}/{run.JobId}")}";
        await machine.Shell("podman rm -f \"$1\" >/dev/null 2>&1; mkdir -p \"$2\"", [name, run.Output], cancellation);
        List<string> arguments = ["podman", "run", "--rm", "--init", "--name", name, "--label", $"dev.suite={run.Space.Suite.Id}", "--memory", $"{Ceiling()}m", "-v", $"{run.Folder}:/work", "-v", $"{run.Output}:/output", "-v", $"dev-cache-{run.ProductId.AsId()}:/cache", "-e", "NUGET_PACKAGES=/cache/nuget"];
        arguments.AddRange(run.Variables("/output").SelectMany(variable => (string[])["-e", $"{variable.Key}={variable.Value}"]));

        foreach (string secret in run.Secrets.Keys)
        {
            if (!Regex.IsMatch(secret, "^[A-Za-z_][A-Za-z0-9_]*$"))
            {
                throw new WorkerException($"'{secret}' cannot be the name of a secret.");
            }

            arguments.AddRange(["-e", secret]);
        }

        arguments.AddRange([image, "sh", "-c", "cd \"$1\" && exec dotnet run --file \"$2\"", "sh", $"/work/{run.Name}", run.Script.AsRelativePath()]);

        try
        {
            return await machine.Run(new MachineCommand { Arguments = arguments, Secrets = run.Secrets, Written = run.Written }, cancellation);
        }
        finally
        {
            // Stopping the client does not stop the container.
            await machine.Run(new MachineCommand { Arguments = ["podman", "rm", "-f", name] }, CancellationToken.None);
        }
    }

    /// <inheritdoc />
    public async Task Remove(SuiteSpace space, string changeId, CancellationToken cancellation = default)
    {
        string key = Short($"{space.Suite.Id}/{changeId}");

        if (entered.TryRemove(key, out IncusEnvironment? environment))
        {
            await environment.DisposeAsync();
        }

        await space.Machine.Run(new MachineCommand { Arguments = ["podman", "rm", "-f", $"devc-{key}", $"devf-{key}"] }, cancellation);
    }

    /// <inheritdoc />
    public Task RemoveProduct(SuiteSpace space, string productId, CancellationToken cancellation = default)
        => space.Machine.Shell("for image in $(podman images -q --filter \"label=dev.product=$1\"); do podman rmi -f \"$image\" >/dev/null; done; podman volume rm -f \"dev-cache-$1\" >/dev/null 2>&1; true", [productId.AsId()], cancellation);

    /// <inheritdoc />
    public async Task Delete(SuiteRef suite, CancellationToken cancellation = default)
    {
        await incus.Ensure(null, cancellation);
        await incus.Machine.Shell("for id in $(podman ps -aq --filter \"label=dev.suite=$1\"); do podman rm -f \"$id\" >/dev/null; done; true", [suite.Id.AsId()], cancellation);
        await incus.Detach(suite, cancellation);
        File.Delete(Path.Combine(Path.GetFullPath(suite.Location), "disk.img"));
        string mounts = Path.Combine(Path.GetFullPath(options.Data), "mounts", Short(suite.Id));

        if (Directory.Exists(mounts))
        {
            foreach (string folder in Directory.GetDirectories(mounts))
            {
                await host.Run(new MachineCommand { Arguments = ["fusermount3", "-u", "-z", folder] }, cancellation);
                Directory.Delete(folder);
            }

            Directory.Delete(mounts);
        }
    }

    /// <inheritdoc />
    public async Task<ResourceUse> Measure(SuiteRef suite, CancellationToken cancellation = default)
    {
        WorkerSettings limits = resources.Effective;
        ResourceUse use = new() { Cpus = limits.VmCpus, MemoryCapacity = limits.VmMemoryGb * 1024L * 1024 * 1024, DiskCapacity = limits.SuiteDiskGb * 1024L * 1024 * 1024 };

        if (!await incus.IsRunning(cancellation))
        {
            return use;
        }

        (long Memory, long Cpu)? before = await State(cancellation);
        long started = Stopwatch.GetTimestamp();
        await Task.Delay(500, cancellation);
        (long Memory, long Cpu)? after = await State(cancellation);
        double percent = before is { } first && after is { } second ? (second.Cpu - first.Cpu) / (Stopwatch.GetElapsedTime(started).TotalMilliseconds * 1_000_000) / limits.VmCpus * 100 : 0;
        CommandResult disk = await incus.Machine.Run(new MachineCommand { Arguments = ["sh", "-c", "mountpoint -q \"$1\" && df -B1 --output=used \"$1\" | tail -n1", "sh", $"/suites/{suite.Id.AsId()}"] }, cancellation);
        return use with
        {
            MemoryBytes = after?.Memory ?? 0,
            CpuPercent = Math.Round(Math.Clamp(percent, 0, 100), 1),
            DiskBytes = long.TryParse(disk.Output.Trim(), CultureInfo.InvariantCulture, out long used) ? used : File.Exists(Path.Combine(suite.Location, "disk.img")) ? await Allocated(Path.Combine(suite.Location, "disk.img"), cancellation) : 0
        };
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (IncusEnvironment environment in entered.Values)
        {
            await environment.DisposeAsync();
        }

        entered.Clear();
    }

    private async Task<long> Allocated(string file, CancellationToken cancellation)
        => long.TryParse((await host.Run(new MachineCommand { Arguments = ["du", "-B1", file] }, cancellation)).Output.Split('\t')[0], CultureInfo.InvariantCulture, out long bytes) ? bytes : 0;

    private async Task<(long Memory, long Cpu)?> State(CancellationToken cancellation)
    {
        if (await incus.Query("/state", cancellation) is not { } json)
        {
            return null;
        }

        using JsonDocument state = JsonDocument.Parse(json);
        return (state.RootElement.GetProperty("memory").GetProperty("usage").GetInt64(), state.RootElement.GetProperty("cpu").GetProperty("usage").GetInt64());
    }

    private string Short(string text)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
}
