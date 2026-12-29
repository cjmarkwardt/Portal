namespace Markwardt.Portal.Dev;

/// <summary>A job a runner took.</summary>
internal sealed record TakenData
{
    /// <summary>Its suite.</summary>
    public required string SuiteId { get; set; }

    /// <summary>The job.</summary>
    public required string JobId { get; set; }
}
