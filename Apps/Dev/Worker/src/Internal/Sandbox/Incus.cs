namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Dev's one virtual machine and its network. It never changes an instance it did not make.
/// </summary>
internal interface IIncus
{
    /// <summary>Gets the name of the virtual machine.</summary>
    string Instance { get; }

    /// <summary>Gets the incus command.</summary>
    string Command { get; }

    /// <summary>Gets the virtual machine as a place to run commands as the user that owns Dev's files.</summary>
    IMachine Machine { get; }

    /// <summary>Makes and starts the virtual machine and its network when they are not running.</summary>
    /// <param name="progress">Is told what is under way.</param>
    /// <param name="cancellation">Cancels the preparation.</param>
    /// <returns>A task that completes once commands can run in it.</returns>
    Task Ensure(Action<string>? progress = null, CancellationToken cancellation = default);

    /// <summary>Gets whether the virtual machine runs.</summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Whether it does.</returns>
    Task<bool> IsRunning(CancellationToken cancellation = default);

    /// <summary>Runs a command in the machine as its administrator.</summary>
    /// <param name="script">A shell script.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>What it wrote.</returns>
    Task<string> Root(string script, IReadOnlyList<string> arguments, CancellationToken cancellation = default);

    /// <summary>Attaches a suite's disk image to the machine and mounts it, made and formatted when it is new.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Where it is mounted in the machine.</returns>
    Task<string> Attach(SuiteRef suite, CancellationToken cancellation = default);

    /// <summary>Gets where a suite's disk is mounted in the machine when it is attached.</summary>
    /// <param name="suite">The suite.</param>
    /// <returns>The folder.</returns>
    string Mounted(SuiteRef suite);

    /// <summary>Unmounts a suite's disk and takes it off the machine.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is off.</returns>
    Task Detach(SuiteRef suite, CancellationToken cancellation = default);

    /// <summary>Asks incus something about the machine.</summary>
    /// <param name="path">The path under the instance.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The JSON answered, or null when it failed.</returns>
    Task<string?> Query(string path, CancellationToken cancellation = default);

    /// <summary>Stops the machine when it runs.</summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is stopped.</returns>
    Task Stop(CancellationToken cancellation = default);

    /// <summary>Removes the machine when this worker made one.</summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is gone.</returns>
    Task Delete(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="options">How the worker was started.</param>
/// <param name="processes">Runs processes.</param>
/// <param name="host">This computer.</param>
/// <param name="settings">The limits of the machine.</param>
/// <param name="resources">The limits in effect.</param>
internal sealed class Incus(WorkerOptions options, IProcessRunner processes, IMachine host, ISettingsStore settings, IResources resources) : IIncus
{
    private static string Short(string text)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..10];

    private readonly string bridge = "devbr0";

    private readonly string image = "images:ubuntu/24.04";

    private readonly int memoryAttempts = 6;

    private readonly SemaphoreSlim gate = new(1, 1);

    private bool ready;

    private WorkerSettings? applied;

    /// <inheritdoc />
    public string Instance { get; } = $"dev-{Short(Path.GetFullPath(options.Data))}";

    /// <inheritdoc />
    public string Command => "incus";

    /// <inheritdoc />
    public IMachine Machine => new VirtualMachine(processes, Command, Instance);

    /// <inheritdoc />
    public async Task<bool> IsRunning(CancellationToken cancellation = default)
        => (await Run(["list", $"^{Instance}$", "-f", "csv", "-c", "s"], cancellation)).Output.Trim().Equals("RUNNING", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc />
    public async Task Ensure(Action<string>? progress = null, CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);

        try
        {
            if (ready && ReferenceEquals(applied, settings.Current) && await IsRunning(cancellation))
            {
                return;
            }

            WorkerSettings set = settings.Current;
            WorkerSettings limits = resources.Effective;
            progress?.Invoke("Preparing the network of the virtual machine");
            await Network(cancellation);
            string existing = (await Must(["list", $"^{Instance}$", "-f", "csv", "-c", "n"], cancellation)).Trim();

            if (existing.Length == 0)
            {
                progress?.Invoke("Creating the virtual machine");
                await Must(["init", image, Instance, "--vm", "--network", bridge, "-c", $"limits.cpu={limits.VmCpus}", "-c", $"limits.memory={limits.VmMemoryGb}GiB", "-c", $"user.dev-data={Short(Path.GetFullPath(options.Data))}", "-d", $"root,size={limits.VmDiskGb}GiB"], cancellation);
                await Must(["config", "device", "set", Instance, "eth0", "security.port_isolation=true"], cancellation);
            }
            else
            {
                if ((await Run(["config", "get", Instance, "user.dev-data"], cancellation)).Output.Trim() != Short(Path.GetFullPath(options.Data)))
                {
                    throw new WorkerException($"The virtual machine {Instance} was not made by this worker.");
                }

                // A limit may only take effect at the next start, and one that fails takes back all set with it.
                await Run(["config", "set", Instance, $"limits.cpu={limits.VmCpus}"], cancellation);
                await Memory(limits.VmMemoryGb, cancellation);
                await Run(["config", "device", "set", Instance, "root", $"size={limits.VmDiskGb}GiB"], cancellation);
            }

            if (!await IsRunning(cancellation))
            {
                progress?.Invoke("Starting the virtual machine");
                await Unplug(cancellation);
                await Must(["start", Instance], cancellation);
            }

            await Wait(["true"], 180, "The virtual machine did not start.", cancellation);
            await Provision(progress, cancellation);
            await Delegate(cancellation);
            await Forget(cancellation);
            applied = set;
            ready = true;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<string> Root(string script, IReadOnlyList<string> arguments, CancellationToken cancellation = default)
    {
        CommandResult result = await Run(["exec", Instance, "-T", "--", "sh", "-c", script, "sh", .. arguments], cancellation);
        return result.IsSuccess ? result.Output : throw new WorkerException($"A command of the virtual machine failed: {result.Tail}");
    }

    /// <inheritdoc />
    public async Task<string> Attach(SuiteRef suite, CancellationToken cancellation = default)
    {
        string device = Device(suite);
        string mounted = Mounted(suite);
        string location = Path.GetFullPath(suite.Location);
        string disk = Path.Combine(location, "disk.img");
        long size = resources.Effective.SuiteDiskGb * 1024L * 1024 * 1024;
        await gate.WaitAsync(cancellation);

        try
        {
            Directory.CreateDirectory(location);
            bool isNew = !File.Exists(disk);
            bool grown = false;

            // The image is sparse: it takes only what has been written to it.
            await using (FileStream stream = new(disk, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
            {
                if (stream.Length < size)
                {
                    grown = !isNew;
                    stream.SetLength(size);
                }
            }

            string source = (await Run(["config", "device", "get", Instance, device, "source"], cancellation)).Output.Trim();

            if (grown && source.Length > 0 && source == disk)
            {
                await Root("umount \"$1\" 2>/dev/null; true", [mounted], cancellation);
                await Must(["config", "device", "remove", Instance, device], cancellation);
                source = "";
            }

            if (source != disk)
            {
                if (source.Length > 0 && !source.StartsWith("Error", StringComparison.Ordinal))
                {
                    await Root("umount \"$1\" 2>/dev/null; true", [mounted], cancellation);
                    await Run(["config", "device", "remove", Instance, device], cancellation);
                }

                await Must(["config", "device", "add", Instance, device, "disk", $"source={disk}"], cancellation);
            }

            string script = """
                set -eu
                if mountpoint -q "$2"; then exit 0; fi
                node=
                for attempt in $(seq 1 60); do
                  node=$(ls /dev/disk/by-id/*incus_"$1" 2>/dev/null | head -n1 || true)
                  [ -n "$node" ] && break
                  sleep 1
                done
                [ -n "$node" ] || { echo "The disk of the suite did not appear."; exit 1; }
                status=0; blkid -p "$node" >/dev/null 2>&1 || status=$?
                if [ "$status" = 2 ]; then mkfs.btrfs -q "$node"; elif [ "$status" != 0 ]; then echo "The disk of the suite cannot be read."; exit 1; fi
                mkdir -p "$2"
                mount -o compress=zstd,user_subvol_rm_allowed "$node" "$2"
                btrfs filesystem resize max "$2" >/dev/null
                chown 1000:1000 "$2"
                """;
            await Root(script, [device, mounted], cancellation);
            return mounted;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public string Mounted(SuiteRef suite)
        => $"/suites/{suite.Key}";

    /// <inheritdoc />
    public async Task Detach(SuiteRef suite, CancellationToken cancellation = default)
    {
        string device = Device(suite);
        await Root("umount \"$1\" 2>/dev/null || umount -l \"$1\" 2>/dev/null; rmdir \"$1\" 2>/dev/null; true", [Mounted(suite)], cancellation);
        await Run(["config", "device", "remove", Instance, device], cancellation);
    }

    /// <inheritdoc />
    public async Task<string?> Query(string path, CancellationToken cancellation = default)
    {
        CommandResult result = await Run(["query", $"/1.0/instances/{Instance}{path}"], cancellation);
        return result.IsSuccess ? result.Output : null;
    }

    /// <inheritdoc />
    public async Task Stop(CancellationToken cancellation = default)
    {
        if (await IsRunning(cancellation))
        {
            await Run(["stop", Instance, "--timeout", "30"], cancellation);
            ready = false;
        }
    }

    /// <inheritdoc />
    public async Task Delete(CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);

        try
        {
            // One that cannot be asked about is left alone, as is one another made.
            CommandResult mark = await Run(["config", "get", Instance, "user.dev-data"], cancellation);

            if (mark.IsSuccess && mark.Output.Trim() == Short(Path.GetFullPath(options.Data)))
            {
                await Must(["delete", Instance, "--force"], cancellation);
                ready = false;
                applied = null;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private string Device(SuiteRef suite)
        => $"d{Short(suite.Key)}";

    // Disks were once attached by their suite alone, each holding copies that are no longer used.
    private async Task Forget(CancellationToken cancellation)
    {
        string[] old = [.. (await Devices(cancellation)).Where(name => name[0] == 's')];

        if (old.Length == 0)
        {
            return;
        }

        await Machine.Run(new MachineCommand { Arguments = ["podman", "rm", "-af"] }, cancellation);
        await Root("for folder in /suites/*; do [ -d \"$folder\" ] || continue; umount \"$folder\" 2>/dev/null || umount -l \"$folder\" 2>/dev/null; rmdir \"$folder\" 2>/dev/null; done; true", [], cancellation);

        foreach (string device in old)
        {
            await Run(["config", "device", "remove", Instance, device], cancellation);
        }
    }

    // The machine would not start without them.
    private async Task Unplug(CancellationToken cancellation)
    {
        foreach (string device in await Devices(cancellation))
        {
            if (!File.Exists((await Must(["config", "device", "get", Instance, device, "source"], cancellation)).Trim()))
            {
                await Must(["config", "device", "remove", Instance, device], cancellation);
            }
        }
    }

    private async Task<IReadOnlyList<string>> Devices(CancellationToken cancellation)
        => [.. (await Must(["config", "device", "list", Instance], cancellation)).Split('\n', StringSplitOptions.TrimEntries).Where(name => Regex.IsMatch(name, "^[sd][0-9a-f]{10}$"))];

    // The bridge lets machines out to the internet, but to nothing of this computer or its networks.
    private async Task Network(CancellationToken cancellation)
    {
        string acl = $"{bridge}-isolated";
        bool isThere = (await Run(["network", "show", bridge], cancellation)).IsSuccess;

        if (!(await Run(["network", "acl", "show", acl], cancellation)).IsSuccess)
        {
            await Must(["network", "acl", "create", acl], cancellation);
        }

        if (!isThere)
        {
            await Must(["network", "create", bridge, "ipv4.address=auto", "ipv4.nat=true", "ipv6.address=none"], cancellation);
        }

        string address = (await Must(["network", "get", bridge, "ipv4.address"], cancellation)).Trim().Split('/')[0];
        string[] own =
        [
            .. NetworkInterface.GetAllNetworkInterfaces()
                .SelectMany(item => item.GetIPProperties().UnicastAddresses)
                .Select(item => item.Address)
                .Where(item => item.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(item))
                .Select(item => $"{item}/32")
        ];
        string[] destinations = [$"{address}/32", "0.0.0.0/8", "127.0.0.0/8", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "169.254.0.0/16", "100.64.0.0/10", "224.0.0.0/4", "fc00::/7", "fe80::/10", .. own.Distinct()];
        string rules = (await Must(["network", "acl", "show", acl], cancellation));

        foreach (string destination in destinations.Where(destination => !rules.Contains($"destination: {destination}", StringComparison.Ordinal)))
        {
            await Run(["network", "acl", "rule", "add", acl, "egress", "action=reject", "state=enabled", $"destination={destination}"], cancellation);
        }

        await Must(["network", "set", bridge, "ipv6.address=none", $"security.acls={acl}", "security.acls.default.egress.action=allow"], cancellation);
        rules = await Must(["network", "acl", "show", acl], cancellation);

        // Without every rule in place the machine would reach what it must not, so it is not used then.
        if (destinations.FirstOrDefault(destination => !rules.Contains(destination, StringComparison.OrdinalIgnoreCase)) is { } missing)
        {
            throw new WorkerException($"The network of the virtual machine could not be restricted: there is no rule for {missing}.");
        }
    }

    private async Task Provision(Action<string>? progress, CancellationToken cancellation)
    {
        if ((await Run(["exec", Instance, "-T", "--", "test", "-f", "/etc/dev-provisioned-3"], cancellation)).IsSuccess)
        {
            await Root("loginctl enable-linger dev; for attempt in $(seq 1 30); do [ -d /run/user/1000 ] && break; sleep 1; done", [], cancellation);
            return;
        }

        progress?.Invoke("Installing what the virtual machine needs");
        await Wait(["sh", "-c", "cloud-init status --wait >/dev/null 2>&1; getent hosts archive.ubuntu.com >/dev/null"], 120, "The virtual machine has no network. A firewall on this computer may block its bridge.", cancellation);
        string script = """
            set -eu
            export DEBIAN_FRONTEND=noninteractive
            apt-get update -qq
            apt-get install -y -qq podman uidmap slirp4netns fuse-overlayfs catatonit git attr btrfs-progs >/dev/null
            if ! id dev >/dev/null 2>&1; then
              existing=$(getent passwd 1000 | cut -d: -f1 || true)
              if [ -n "$existing" ]; then pkill -u "$existing" || true; userdel -r "$existing" >/dev/null 2>&1 || userdel "$existing"; fi
              groupdel dev 2>/dev/null || true
              useradd -m -u 1000 -U -s /bin/sh dev
            fi
            grep -q '^dev:' /etc/subuid || usermod --add-subuids 100000-165535 --add-subgids 100000-165535 dev
            echo 'kernel.apparmor_restrict_unprivileged_userns=0' > /etc/sysctl.d/99-dev.conf
            sysctl -q -p /etc/sysctl.d/99-dev.conf || true
            mkdir -p /suites
            loginctl enable-linger dev
            for attempt in $(seq 1 30); do [ -d /run/user/1000 ] && break; sleep 1; done
            touch /etc/dev-provisioned-3
            """;
        await Root(script, [], cancellation);
    }

    // Gives containers their own processor share and memory ceiling, from when the user's session next starts.
    private async Task Delegate(CancellationToken cancellation)
        => await Root("f=/etc/systemd/system/user@.service.d/dev-delegate.conf; [ -f \"$f\" ] || { mkdir -p \"${f%/*}\" && printf '[Service]\\nDelegate=cpu cpuset io memory pids\\n' > \"$f\" && systemctl daemon-reload; }", [], cancellation);

    private async Task Wait(IReadOnlyList<string> command, int seconds, string failure, CancellationToken cancellation)
    {
        long started = Stopwatch.GetTimestamp();

        while (!(await Run(["exec", Instance, "-T", "--", .. command], cancellation)).IsSuccess)
        {
            if (Stopwatch.GetElapsedTime(started) > TimeSpan.FromSeconds(seconds))
            {
                throw new WorkerException(failure);
            }

            await Task.Delay(TimeSpan.FromSeconds(2), cancellation);
        }
    }

    // A running machine gives memory back slowly and incus stops waiting part of the way, so it is asked again.
    private async Task Memory(int gigabytes, CancellationToken cancellation = default)
    {
        for (int attempt = 0; attempt < memoryAttempts; attempt++)
        {
            if ((await Run(["config", "set", Instance, $"limits.memory={gigabytes}GiB"], cancellation)).IsSuccess)
            {
                return;
            }
        }
    }

    private Task<CommandResult> Run(IReadOnlyList<string> arguments, CancellationToken cancellation)
        => host.Run(new MachineCommand { Arguments = [Command, .. arguments] }, cancellation);

    private async Task<string> Must(IReadOnlyList<string> arguments, CancellationToken cancellation)
        => (await host.Must(new MachineCommand { Arguments = [Command, .. arguments] }, cancellation)).Output;
}
