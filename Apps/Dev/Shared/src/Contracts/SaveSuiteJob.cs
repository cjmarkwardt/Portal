namespace Markwardt.Portal.Dev.Shared;

/// <summary>Assigns a suite job.</summary>
public sealed record SaveSuiteJob : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The job and who does it.</summary>
    public required SuiteJob Job { get; init; }
}
