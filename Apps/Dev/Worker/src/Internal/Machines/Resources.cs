namespace Markwardt.Portal.Dev.Worker;

/// <summary>What this computer has and what of it Dev may use.</summary>
internal interface IResources
{
    /// <summary>The computer, with the limits that follow from it.</summary>
    MachineInfo Machine { get; }

    /// <summary>The settings with each limit that is not set taken from the computer.</summary>
    WorkerSettings Effective { get; }
}

/// <inheritdoc />
/// <param name="options">How the worker was started.</param>
/// <param name="settings">The limits set.</param>
internal sealed class Resources(WorkerOptions options, ISettingsStore settings) : IResources
{
    private readonly long gigabyte = 1024L * 1024 * 1024;

    /// <inheritdoc />
    public MachineInfo Machine
    {
        get
        {
            int cpus = Environment.ProcessorCount;
            int memory = Math.Max(1, (int)Math.Round((double)Memory() / gigabyte));
            int disk = Math.Max(1, (int)(new DriveInfo(Path.GetFullPath(options.Data)).TotalSize / gigabyte));
            return new()
            {
                Cpus = cpus,
                MemoryGb = memory,
                DiskGb = disk,
                DefaultCpus = Math.Clamp((cpus * 3 + 3) / 4, Math.Min(2, cpus), cpus),
                DefaultMemoryGb = Math.Max(2, memory / 2),
                DefaultVmDiskGb = Math.Clamp(disk / 8, 20, 100),
                DefaultSuiteDiskGb = Math.Clamp(disk / 4, 20, 500),
            };
        }
    }

    /// <inheritdoc />
    public WorkerSettings Effective
    {
        get
        {
            WorkerSettings set = settings.Current;
            MachineInfo machine = Machine;
            return set with
            {
                VmCpus = set.VmCpus > 0 ? set.VmCpus : machine.DefaultCpus,
                VmMemoryGb = set.VmMemoryGb > 0 ? set.VmMemoryGb : machine.DefaultMemoryGb,
                VmDiskGb = set.VmDiskGb > 0 ? set.VmDiskGb : machine.DefaultVmDiskGb,
                SuiteDiskGb = set.SuiteDiskGb > 0 ? set.SuiteDiskGb : machine.DefaultSuiteDiskGb,
            };
        }
    }

    private long Memory()
        => File.Exists("/proc/meminfo") && File.ReadLines("/proc/meminfo").FirstOrDefault(line => line.StartsWith("MemTotal:", StringComparison.Ordinal)) is { } total
            && long.TryParse(total.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], CultureInfo.InvariantCulture, out long kilobytes)
                ? kilobytes * 1024
                : GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
}
