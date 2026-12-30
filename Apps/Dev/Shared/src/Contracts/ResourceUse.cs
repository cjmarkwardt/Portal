namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What a suite uses.
/// </summary>
public sealed record ResourceUse
{
    /// <summary>Memory in use by what works on the suite.</summary>
    public long MemoryBytes { get; init; } = 0;

    /// <summary>Its cap.</summary>
    public long MemoryCapacity { get; init; } = 0;

    /// <summary>Processor use.</summary>
    public double CpuPercent { get; init; } = 0;

    /// <summary>Its cap.</summary>
    public int Cpus { get; init; } = 0;

    /// <summary>Disk the suite takes.</summary>
    public long DiskBytes { get; init; } = 0;

    /// <summary>Its cap.</summary>
    public long DiskCapacity { get; init; } = 0;

    /// <summary>AI work and remote actions running.</summary>
    public int RunningWork { get; init; } = 0;

    /// <summary>Waiting for a slot.</summary>
    public int QueuedWork { get; init; } = 0;

    /// <summary>The disk used, by kind.</summary>
    public IReadOnlyList<DiskPart> DiskParts { get; init; } = [];
}
