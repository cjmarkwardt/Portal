namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Checks what isolation needs of this computer, and sets it up.
/// </summary>
internal interface IIsolation
{
    /// <summary>Checks the requirements.</summary>
    /// <param name="cancellation">Cancels the check.</param>
    /// <returns>What is there and what is under way.</returns>
    Task<IsolationSetup> Check(CancellationToken cancellation = default);

    /// <summary>Sets up what is missing, when this user may act as the administrator without a password, and then prepares the virtual machine.</summary>
    /// <param name="cancellation">Cancels the setup.</param>
    /// <returns>How it went, or the command to run once.</returns>
    Task<IsolationSetup> SetUp(CancellationToken cancellation = default);

    /// <summary>Removes the virtual machine, once nothing is preparing it.</summary>
    /// <param name="isKept">Whether it is only stopped.</param>
    /// <param name="cancellation">Cancels the removal.</param>
    /// <returns>A task that completes once it is gone.</returns>
    Task Remove(bool isKept, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="options">How the worker was started.</param>
/// <param name="host">This computer.</param>
/// <param name="incus">The virtual machine.</param>
internal sealed class Isolation(WorkerOptions options, IMachine host, IIncus incus) : IIsolation
{
    private readonly string bridge = "devbr0";

    private string? progress;

    private string? failure;

    private Task preparing = Task.CompletedTask;

    /// <inheritdoc />
    public async Task<IsolationSetup> Check(CancellationToken cancellation = default)
    {
        if (Family() is null)
        {
            return new IsolationSetup { IsSupported = false, IsReady = false, Checks = [new SetupCheck { Name = "System", IsMet = false, Detail = "Isolation can be set up on Debian, Red Hat and Arch based Linux systems only." }] };
        }

        string firewall = await Firewall(cancellation);
        bool isInstalled = await Has("incus", cancellation);
        bool isMounting = await Has("sshfs", cancellation);
        bool hasTools = await Has("git", cancellation) && await Has("tar", cancellation);
        CommandResult? access = isInstalled ? await host.Run(new MachineCommand { Arguments = ["incus", "storage", "list", "-f", "csv"] }, cancellation) : null;
        bool isAllowed = access is { IsSuccess: true } && access.Output.Trim().Length > 0;
        bool isOpen = firewall.Length == 0 || (File.Exists(Marker) && await File.ReadAllTextAsync(Marker, cancellation) == firewall);
        bool isVirtual = File.Exists("/dev/kvm");
        List<SetupCheck> checks =
        [
            new() { Name = "Virtualization", IsMet = isVirtual, Detail = isVirtual ? null : "No /dev/kvm: virtualization is off in the firmware or not available here, which setting up cannot fix." },
            new() { Name = "Incus", IsMet = isInstalled, Detail = isInstalled ? null : "Not installed." },
            new() { Name = "Access", IsMet = isAllowed, Detail = isAllowed ? null : !isInstalled ? "Needs Incus." : access!.IsSuccess ? "Incus is not initialized." : "Dev's user may not use Incus: it must be in the incus-admin group, which takes effect when the service starts again after logging in anew." },
            new() { Name = "sshfs", IsMet = isMounting, Detail = isMounting ? null : "Not installed." },
            new() { Name = "git", IsMet = hasTools, Detail = hasTools ? null : "Not installed." },
            new() { Name = "Firewall", IsMet = isOpen, Detail = firewall.Length == 0 ? null : isOpen ? $"Opened for {firewall}." : $"{firewall} blocks the virtual machine's network until it is opened." }
        ];
        bool isBusy = !preparing.IsCompleted;
        return new IsolationSetup { IsSupported = true, IsReady = checks.All(check => check.IsMet) && !isBusy && failure is null, Checks = checks, IsBusy = isBusy, Progress = isBusy ? progress : null, Output = failure };
    }

    /// <inheritdoc />
    public async Task<IsolationSetup> SetUp(CancellationToken cancellation = default)
    {
        IsolationSetup before = await Check(cancellation);

        if (!before.IsSupported || before.IsBusy)
        {
            return before;
        }

        failure = null;

        if (before.Checks.All(check => check.IsMet))
        {
            Prepare();
            return await Check(cancellation);
        }

        string firewall = await Firewall(cancellation);
        string file = Path.Combine(options.Data, "isolation-setup.sh");
        Directory.CreateDirectory(options.Data);
        bool isMissing = before.Checks.Any(check => !check.IsMet && check.Name is "Incus" or "sshfs" or "git");
        await File.WriteAllTextAsync(file, Script(isMissing ? Family() : null, firewall), cancellation);
        string manual = $"sudo sh {file.Quoted()}";
        bool isRoot = Environment.IsPrivilegedProcess;

        if (!isRoot && !(await host.Run(new MachineCommand { Arguments = ["sudo", "-n", "true"] }, cancellation)).IsSuccess)
        {
            return before with { Output = "Administrator rights need a password. Run the command in a terminal on the server's computer, then check again.", ManualCommand = manual };
        }

        CommandResult result = await host.Run(new MachineCommand { Arguments = isRoot ? ["sh", file] : ["sudo", "-n", "sh", file] }, cancellation);
        IsolationSetup after = await Check(cancellation);

        if (!result.IsSuccess)
        {
            return after with { Output = result.Tail, ManualCommand = manual };
        }

        if (after.Checks.All(check => check.IsMet))
        {
            Prepare();
            return (await Check(cancellation)) with { Output = result.Tail };
        }

        return after with { Output = $"{result.Tail}\nWhat is still missing takes effect once Dev's worker starts again: log out and back in, or restart the computer." };
    }

    /// <inheritdoc />
    public async Task Remove(bool isKept, CancellationToken cancellation = default)
    {
        await preparing.WaitAsync(cancellation);

        if (await Has(incus.Command, cancellation))
        {
            await (isKept ? incus.Stop(cancellation) : incus.Delete(cancellation));
        }

        failure = null;
    }

    private void Prepare()
    {
        progress = "Preparing the virtual machine";
        preparing = Task.Run(
            async () =>
            {
                try
                {
                    await incus.Ensure(step => progress = step);
                }
                catch (Exception exception)
                {
                    failure = exception.Message;
                }
            },
            CancellationToken.None);
    }

    private string Marker => Path.Combine(options.Data, "isolation-firewall");

    private string? Family()
    {
        if (!OperatingSystem.IsLinux() || !File.Exists("/etc/os-release"))
        {
            return null;
        }

        HashSet<string> names = [.. File.ReadAllLines("/etc/os-release").Where(line => line.StartsWith("ID=", StringComparison.Ordinal) || line.StartsWith("ID_LIKE=", StringComparison.Ordinal)).SelectMany(line => line[(line.IndexOf('=', StringComparison.Ordinal) + 1)..].Trim('"').Split(' '))];
        return names.Overlaps(["debian", "ubuntu"]) ? "debian" : names.Overlaps(["fedora", "rhel", "centos"]) ? "redhat" : names.Contains("arch") ? "arch" : null;
    }

    private async Task<string> Firewall(CancellationToken cancellation)
    {
        if (File.Exists("/etc/ufw/ufw.conf") && (await File.ReadAllLinesAsync("/etc/ufw/ufw.conf", cancellation)).Any(line => line.Trim() == "ENABLED=yes"))
        {
            return "ufw";
        }

        return (await host.Run(new MachineCommand { Arguments = ["systemctl", "is-active", "--quiet", "firewalld"] }, cancellation)).IsSuccess ? "firewalld" : "";
    }

    private async Task<bool> Has(string command, CancellationToken cancellation)
        => (await host.Run(new MachineCommand { Arguments = ["sh", "-c", "command -v \"$1\"", "sh", command] }, cancellation)).IsSuccess;

    private string Script(string? family, string firewall)
    {
        StringBuilder script = new();
        script.AppendLine("set -eu");
        script.AppendLine(family switch
        {
            "debian" => "export DEBIAN_FRONTEND=noninteractive\napt-get update -qq\napt-cache show incus >/dev/null 2>&1 || { echo 'This release has no incus package. Add the Zabbly repository (https://github.com/zabbly/incus) and set up again.'; exit 1; }\napt-get install -y incus qemu-system-x86 ovmf sshfs git",
            "redhat" => "dnf info incus >/dev/null 2>&1 || { echo 'This system has no incus package. Fedora has it; RHEL based systems need Incus from a third party repository. Install it, then set up again.'; exit 1; }\ndnf install -y incus qemu-kvm edk2-ovmf fuse-sshfs git",
            "arch" => "pacman -Sy --noconfirm --needed incus qemu-base edk2-ovmf sshfs git",
            _ => ""
        });
        script.AppendLine("grep -q '^root:' /etc/subuid 2>/dev/null || echo 'root:1000000:1000000000' >> /etc/subuid");
        script.AppendLine("grep -q '^root:' /etc/subgid 2>/dev/null || echo 'root:1000000:1000000000' >> /etc/subgid");
        script.AppendLine("getent group incus-admin >/dev/null || groupadd incus-admin");
        script.AppendLine($"usermod -aG incus-admin {Environment.UserName.Quoted()}");
        script.AppendLine("systemctl enable --now incus.socket || true");
        script.AppendLine("systemctl enable --now incus.service || true");
        script.AppendLine("[ -n \"$(incus storage list -f csv 2>/dev/null)\" ] || incus admin init --minimal");

        if (firewall == "ufw")
        {
            script.AppendLine($"ufw allow in on {bridge} to any port 67 proto udp");
            script.AppendLine($"ufw allow in on {bridge} to any port 53");
            script.AppendLine($"ufw route allow in on {bridge}");
            script.AppendLine($"ufw route allow out on {bridge}");
        }
        else if (firewall == "firewalld")
        {
            script.AppendLine($"firewall-cmd --permanent --get-zones | grep -qw {bridge} || firewall-cmd --permanent --new-zone={bridge}");
            script.AppendLine($"firewall-cmd --permanent --zone={bridge} --add-service=dhcp --add-service=dns");
            script.AppendLine($"firewall-cmd --permanent --zone={bridge} --add-interface={bridge}");
            script.AppendLine($"firewall-cmd --permanent --get-policies | grep -qw {bridge} || firewall-cmd --permanent --new-policy={bridge}");
            script.AppendLine($"firewall-cmd --permanent --policy={bridge} --add-ingress-zone={bridge}");
            script.AppendLine($"firewall-cmd --permanent --policy={bridge} --add-egress-zone=ANY");
            script.AppendLine($"firewall-cmd --permanent --policy={bridge} --set-target=ACCEPT");
            script.AppendLine("firewall-cmd --reload");
        }

        // The script records that it opened the firewall, so that it counts when run by hand too.
        if (firewall.Length > 0)
        {
            script.AppendLine($"rm -f {Marker.Quoted()}");
            script.AppendLine($"printf %s {firewall.Quoted()} > {Marker.Quoted()}");
            script.AppendLine($"chown {Environment.UserName.Quoted()} {Marker.Quoted()}");
        }

        script.AppendLine("echo 'Isolation is configured.'");
        return script.ToString();
    }
}
