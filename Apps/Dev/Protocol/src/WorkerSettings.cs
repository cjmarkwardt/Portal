namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// The limits of a runner's worker.
/// </summary>
public sealed record WorkerSettings
{
    /// <summary>Processors of the virtual machine; 0 follows the computer.</summary>
    public int VmCpus { get; init; }

    /// <summary>Its memory; 0 follows the computer.</summary>
    public int VmMemoryGb { get; init; }

    /// <summary>Its own disk; 0 follows the computer.</summary>
    public int VmDiskGb { get; init; }

    /// <summary>The largest a suite's disk image may grow; 0 follows the computer.</summary>
    public int SuiteDiskGb { get; init; }
}
