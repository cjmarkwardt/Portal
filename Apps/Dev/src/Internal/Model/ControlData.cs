namespace Markwardt.Portal.Dev;

/// <summary>A request waiting for a runner.</summary>
internal sealed record ControlData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The order.</summary>
    public long Order { get; set; }

    /// <summary>The runner.</summary>
    public string ComputerId { get; set; } = "";

    /// <summary>The suite of the work to hand out.</summary>
    public string? SuiteId { get; set; }

    /// <summary>The work to hand out, built when the runner takes it.</summary>
    public string? WorkId { get; set; }

    /// <summary>The job.</summary>
    public RunnerJob? Job { get; set; }
}
