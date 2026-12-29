namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The size of a computer and the limits that follow from it.
/// </summary>
public sealed record MachineInfo
{
    /// <summary>Its processors.</summary>
    public int Cpus { get; init; }

    /// <summary>Its memory.</summary>
    public int MemoryGb { get; init; }

    /// <summary>The size of the drive Dev's data is on.</summary>
    public int DiskGb { get; init; }

    /// <summary>The processors used when no limit is set.</summary>
    public int DefaultCpus { get; init; }

    /// <summary>The memory used when no limit is set.</summary>
    public int DefaultMemoryGb { get; init; }

    /// <summary>The disk of the virtual machine when no limit is set.</summary>
    public int DefaultVmDiskGb { get; init; }

    /// <summary>The disk of each suite when no limit is set.</summary>
    public int DefaultSuiteDiskGb { get; init; }
}
