namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Has the runner of this computer carry out a local run.
/// </summary>
public sealed record LocalRun : IRequest<Done>
{
    /// <summary>The run.</summary>
    public required string RunId { get; init; }

    /// <summary>What it shows Dev to take the run.</summary>
    public required string Ticket { get; init; }
}
