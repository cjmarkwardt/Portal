namespace Markwardt.Portal.Dev.Shared;

/// <summary>Asks the runner of this computer how much of its limits engines' work uses now.</summary>
public sealed record GetLocalUse : IRequest<LocalUse>;

/// <summary>What of a computer is in use and counts against its runner's limits, which actions do not.</summary>
public sealed record LocalUse
{
    /// <summary>The processors in use.</summary>
    public double Cpus { get; init; } = 0;

    /// <summary>The memory in use, in bytes.</summary>
    public long MemoryBytes { get; init; } = 0;

    /// <summary>The disk each suite kept here uses, the fullest first.</summary>
    public IReadOnlyList<SuiteDiskUse> Disks { get; init; } = [];
}

/// <summary>The disk one suite uses on a computer.</summary>
public sealed record SuiteDiskUse
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The bytes it uses.</summary>
    public required long Bytes { get; init; }
}
