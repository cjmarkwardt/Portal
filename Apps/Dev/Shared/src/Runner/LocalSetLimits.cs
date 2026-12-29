namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets how much of this computer local engines' work may use; 0 follows the computer.
/// </summary>
public sealed record LocalSetLimits : IRequest<Done>
{
    /// <summary>The limits.</summary>
    public required RunnerLimits Limits { get; init; }
}

/// <summary>
/// How much of a computer local engines' work may use, shared by every account registered there.
/// </summary>
public sealed record RunnerLimits
{
    /// <summary>Processors.</summary>
    public int Cpus { get; init; }

    /// <summary>Memory.</summary>
    public int MemoryGb { get; init; }

    /// <summary>Disk for each suite.</summary>
    public int DiskGb { get; init; }
}
