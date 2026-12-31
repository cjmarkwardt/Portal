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
    private readonly double fullShare = 0.9;

    private readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new();

    private readonly ConcurrentDictionary<string, IncusEnvironment> entered = new();

    /// <inheritdoc />
    // The AI's commands running now, which the next one gives way to when memory is short.
    private int commands;

    // Restoring and building are limited in time and leave no server behind; the script itself is not limited.
    private readonly string steps = """
        cd "$1" || exit 1
        step() { printf '\001%s\001' "$1"; }
        step 'Restoring packages'
        DOTNET_CLI_USE_MSBUILD_SERVER=0 MSBUILDDISABLENODEREUSE=1 UseSharedCompilation=false timeout -k 10 "$3" sh -c 'dotnet restore "$1" && printf "\001Building\001" && dotnet build --no-restore "$1"' sh "$2"
        code=$?
        if [ "$code" = 124 ] || [ "$code" = 137 ]; then echo "Restoring and building took too long and were stopped."; exit 124; fi
        [ "$code" = 0 ] || exit "$code"
        step Running
        exec dotnet run --no-build "$2"
        """;

    // A Deploy is built where its script is, so that nothing in the folder it runs in tells the SDK anything.
    private readonly string deploySteps = """
        cd "$1" || exit 1
        step() { printf '\001%s\001' "$1"; }
        step 'Restoring packages'
        DOTNET_CLI_USE_MSBUILD_SERVER=0 MSBUILDDISABLENODEREUSE=1 UseSharedCompilation=false timeout -k 10 "$3" sh -c 'dotnet restore "$1" && printf "\001Building\001" && dotnet build --no-restore --output /tmp/dev-deploy "$1"' sh "$2"
        code=$?
        if [ "$code" = 124 ] || [ "$code" = 137 ]; then echo "Restoring and building took too long and were stopped."; exit 124; fi
        [ "$code" = 0 ] || exit "$code"
        step Running
        cd "$4" || exit 1
        set -- /tmp/dev-deploy/*.runtimeconfig.json
        exec dotnet "${1%.runtimeconfig.json}.dll"
        """;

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
        ActionRun setup = new() { Space = space, JobId = "setup", ProductId = spec.Copy.ProductId, Name = spec.Copy.Name, Folder = spec.Copy.Root, Uses = spec.Uses, Script = "", Output = "", ChangeId = spec.Copy.ChangeId, LineId = spec.Copy.LineId };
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
        // The change reads the packages merged code has cached and keeps what it adds to itself.
        string upper = Upper(key);
        string[] cache = ["-v", $"{await Cache(machine, spec.Copy.ProductId, cancellation)}:/cache:O,upperdir={upper}/upper,workdir={upper}/work", "-e", "NUGET_PACKAGES=/cache/nuget"];
        await machine.Shell("mkdir -p \"$1/upper\" \"$1/work\"", [upper], cancellation);
        string specification = Short(string.Join('\n', [image, ceiling, .. mounts, .. cache]));
        CommandResult kept = await machine.Run(new MachineCommand { Arguments = ["sh", "-c", "[ \"$(podman inspect -f '{{index .Config.Labels \"dev.spec\"}}' \"$1\" 2>/dev/null)\" = \"$2\" ] && podman start \"$1\" >/dev/null", "sh", container, specification] }, cancellation);

        if (!kept.IsSuccess)
        {
            await machine.Run(new MachineCommand { Arguments = ["podman", "rm", "-f", container] }, cancellation);
            await machine.Must(new MachineCommand { Arguments = ["podman", "run", "-d", "--init", "--name", container, "--label", $"dev.spec={specification}", "--label", $"dev.suite={space.Suite.Id}", "--memory", ceiling, .. mounts, .. cache, "-w", "/work", image, "sleep", "infinity"] }, cancellation);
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
        (string image, string? problem) = run.IsDeploy ? (await images.Base(machine, cancellation), null) : await images.Product(run, cancellation);

        if (problem is not null)
        {
            return new CommandResult { ExitCode = 1, Error = $"Setup failed: {problem}" };
        }

        string name = $"devr-{Short($"{run.Space.Suite.Id}/{run.JobId}")}";
        await machine.Shell("podman rm -f \"$1\" >/dev/null 2>&1; mkdir -p \"$2\"", [name, run.Output], cancellation);
        // Only merged code adds to the product's cache; anything else writes over it in a layer thrown away with the run.
        // Deploy has a cache that no product code ever writes to, since it is given secrets.
        string cache = $"{await Cache(machine, run.IsDeploy ? DeployCache(run.ProductId) : run.ProductId, cancellation)}:/cache{(run.ChangeId is null ? "" : ":O")}";
        List<string> arguments = ["podman", "run", "--rm", "--init", "--name", name, "--label", $"dev.suite={run.Space.Suite.Id}", "--memory", $"{Ceiling()}m", "-v", $"{run.Folder}:/work", "-v", $"{run.Output}:/output", "-v", cache, "-e", "NUGET_PACKAGES=/cache/nuget"];
        arguments.AddRange(run.Variables("/output").SelectMany(variable => (string[])["-e", $"{variable.Key}={variable.Value}"]));

        foreach (string secret in run.Secrets.Keys)
        {
            if (!Regex.IsMatch(secret, "^[A-Za-z_][A-Za-z0-9_]*$"))
            {
                throw new WorkerException($"'{secret}' cannot be the name of a secret.");
            }

            arguments.AddRange(["-e", secret]);
        }

        string seconds = $"{(int)Math.Ceiling(options.BuildLimit.TotalSeconds)}";
        arguments.AddRange(run.IsDeploy
            ? [image, "sh", "-c", deploySteps, "sh", $"/work/{run.Uses[0].Name}", run.Script.AsRelativePath(), seconds, $"/work/{run.Name}"]
            : [image, "sh", "-c", steps, "sh", $"/work/{run.Name}", run.Script.AsRelativePath(), seconds]);
        StepFilter filter = new(run.Written, run.Step);

        try
        {
            CommandResult result = await machine.Run(new MachineCommand { Arguments = arguments, Secrets = run.Secrets, Written = filter.Pass }, cancellation);
            return result with { Output = StepFilter.Strip(result.Output), Error = StepFilter.Strip(result.Error) };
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
        await space.Machine.Run(new MachineCommand { Arguments = ["podman", "unshare", "rm", "-rf", Upper(key)] }, cancellation);
    }

    /// <inheritdoc />
    public Task RemoveProduct(SuiteSpace space, string productId, CancellationToken cancellation = default)
        => space.Machine.Shell("for image in $(podman images -q --filter \"label=dev.product=$1\"); do podman rmi -f \"$image\" >/dev/null; done; podman volume rm -f \"dev-cache-$1\" \"dev-cache-$2\" >/dev/null 2>&1; rm -f \"$HOME/.dev-cache-used/$1\" \"$HOME/.dev-cache-used/$2\"; true", [productId.AsId(), DeployCache(productId).AsId()], cancellation);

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
        long disk = await DiskUsed(suite, cancellation);
        IReadOnlyList<DiskPart> parts = await Parts(suite, cancellation);
        return use with
        {
            DiskParts = parts,
            MemoryBytes = after?.Memory ?? 0,
            CpuPercent = Math.Round(Math.Clamp(percent, 0, 100), 1),
            DiskBytes = disk
        };
    }

    /// <inheritdoc />
    public async Task<long> DiskUsed(SuiteRef suite, CancellationToken cancellation = default)
    {
        // Inside the machine where it is there and the disk attached, and else by what the image takes here.
        if (await incus.IsRunning(cancellation))
        {
            CommandResult disk = await incus.Machine.Run(new MachineCommand { Arguments = ["sh", "-c", "mountpoint -q \"$1\" && df -B1 --output=used \"$1\" | tail -n1", "sh", $"/suites/{suite.Id.AsId()}"] }, cancellation);
            if (long.TryParse(disk.Output.Trim(), CultureInfo.InvariantCulture, out long used))
            {
                return used;
            }
        }

        string image = Path.Combine(suite.Location, "disk.img");
        return File.Exists(image) ? await Allocated(image, cancellation) : 0;
    }

    /// <inheritdoc />
    public async Task<double> Fill(SuiteSpace space, CancellationToken cancellation = default)
        => await Used(space.Machine, space.Root, cancellation);

    /// <inheritdoc />
    public async Task Tidy(SuiteSpace space, IReadOnlyList<SetupUse> uses, CancellationToken cancellation = default)
    {
        IMachine machine = space.Machine;

        if (uses.Count > 0)
        {
            string standard = await images.Base(machine, cancellation);
            string keep = string.Join(' ', uses.Where(use => use.Script is not null).Select(use => images.Tag(standard, use.ProductId, use.Script!, use.ChangeId)));

            foreach (string product in uses.Select(use => use.ProductId).Distinct())
            {
                // One a container still uses is refused, and goes another time.
                await machine.Shell("for image in $(podman images --filter \"label=dev.product=$1\" --format '{{.Repository}}:{{.Tag}}'); do case \" $2 \" in *\" $image \"*) ;; *) podman rmi \"$image\" >/dev/null 2>&1 ;; esac; done; true", [product.AsId(), keep], cancellation);
            }
        }

        await machine.Run(new MachineCommand { Arguments = ["podman", "image", "prune", "-f"] }, cancellation);

        // Near the limit of the machine's own disk, caches go, the longest unused first; all can be fetched again.
        foreach (string product in (await machine.Shell("ls -1tr \"$HOME/.dev-cache-used\" 2>/dev/null; true", [], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (await Used(machine, "/", cancellation) < fullShare)
            {
                break;
            }

            await machine.Shell("podman volume rm \"dev-cache-$1\" >/dev/null 2>&1 && rm -f \"$HOME/.dev-cache-used/$1\"; true", [product], cancellation);
        }

        await incus.Root("btrfs filesystem sync \"$1\" && fstrim \"$1\"; fstrim / 2>/dev/null; true", [space.Root], cancellation);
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

    private string DeployCache(string productId)
        => $"deploy-{productId}";

    private string Upper(string key)
        => $"/home/dev/.dev-upper/{key}";

    private async Task<string> Cache(IMachine machine, string productId, CancellationToken cancellation)
    {
        string volume = $"dev-cache-{productId.AsId()}";
        await machine.Shell("podman volume create --ignore \"$1\" >/dev/null && mkdir -p \"$HOME/.dev-cache-used\" && touch \"$HOME/.dev-cache-used/$2\"", [volume, productId], cancellation);
        return volume;
    }

    private async Task<double> Used(IMachine machine, string path, CancellationToken cancellation)
    {
        CommandResult result = await machine.Run(new MachineCommand { Arguments = ["df", "--output=pcent", path] }, cancellation);
        return double.TryParse(result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Trim().TrimEnd('%'), CultureInfo.InvariantCulture, out double percent) ? percent / 100 : 0;
    }

    private async Task<IReadOnlyList<DiskPart>> Parts(SuiteRef suite, CancellationToken cancellation)
    {
        // Copies are counted by what they alone hold: the rest of them is the repositories' large files.
        string script = """
            root=$1
            mountpoint -q "$root" || exit 0
            total() { column=$1; shift; btrfs filesystem du -s --raw "$@" 2>/dev/null | awk -v column="$column" 'NR > 1 { sum += $column } END { printf "%.0f", sum }'; }
            printf 'Repositories And Large Files\t%s\n' "$(total 1 "$root/repos")"
            printf 'Copies\t%s\n' "$(total 2 $(ls -d "$root/copies" "$root/gits" "$root/shared" "$root/prepared" "$root/build" 2>/dev/null))"
            sum=0
            base=$(podman images --filter 'reference=localhost/dev-base' --format '{{.ID}}' | head -n1)
            common=$([ -n "$base" ] && podman image inspect -f '{{.Size}}' "$base" || echo 0)
            for repository in "$root"/repos/*.git; do
              name=${repository##*/}; product=${name%.git}
              for cache in "dev-cache-$product" "dev-cache-deploy-$product"; do
                folder=$(podman volume inspect -f '{{.Mountpoint}}' "$cache" 2>/dev/null)
                [ -n "$folder" ] && sum=$((sum + $(podman unshare du -s -B1 "$folder" 2>/dev/null | cut -f1)))
              done
              for image in $(podman images --filter "label=dev.product=$product" --format '{{.ID}}'); do
                sum=$((sum + $(podman image inspect -f '{{.Size}}' "$image") - common))
              done
            done
            printf 'Package Caches and Setup Images\t%s\n' "$sum"
            """;
        CommandResult result = await incus.Machine.Run(new MachineCommand { Arguments = ["sh", "-c", script, "sh", $"/suites/{suite.Id.AsId()}"] }, cancellation);
        return
        [
            .. result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Split('\t'))
                .Where(parts => parts.Length == 2)
                .Select(parts => new DiskPart { Name = parts[0], Bytes = long.TryParse(parts[1], CultureInfo.InvariantCulture, out long size) ? Math.Max(0, size) : 0 })
        ];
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
