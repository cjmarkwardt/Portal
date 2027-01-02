namespace Markwardt.Portal.Dev.Shared;

/// <summary>How many of a mission's changes are where.</summary>
public sealed record CycleCounts
{
    /// <summary>Worked on.</summary>
    public int Working { get; init; }

    /// <summary>Waiting for a person.</summary>
    public int NeedsYou { get; init; }

    /// <summary>Stuck.</summary>
    public int Stuck { get; init; }

    /// <summary>Merged.</summary>
    public int Merged { get; init; }

    /// <summary>Gets those that are still to be merged.</summary>
    public int Unmerged => Working + NeedsYou + Stuck;
}
