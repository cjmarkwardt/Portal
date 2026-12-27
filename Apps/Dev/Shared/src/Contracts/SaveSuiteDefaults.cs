namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Saves a suite's AI defaults.
/// </summary>
public sealed record SaveSuiteDefaults : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The defaults.</summary>
    public required AiDefaults Defaults { get; init; }
}
