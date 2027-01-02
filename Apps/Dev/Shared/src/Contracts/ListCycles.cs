namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Gets the missions of a suite whose changes the viewer sees.
/// </summary>
public sealed record ListCycles : IRequest<CycleList>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>Only those of this product.</summary>
    public string? ProductId { get; init; }

    /// <summary>Only those of this line.</summary>
    public string? LineId { get; init; }
}
