namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What is set for all of Dev.
/// </summary>
public sealed record DevSettings
{
    /// <summary>Processors of the virtual machine; 0 follows the computer.</summary>
    public int VmCpus { get; init; }

    /// <summary>Its memory; 0 follows the computer.</summary>
    public int VmMemoryGb { get; init; }

    /// <summary>Its own disk; 0 follows the computer.</summary>
    public int VmDiskGb { get; init; }

    /// <summary>The largest a suite's disk image may grow; 0 follows the computer.</summary>
    public int SuiteDiskGb { get; init; }

    /// <summary>Whether text can be dictated.</summary>
    public bool DictationEnabled { get; init; } = false;
}
