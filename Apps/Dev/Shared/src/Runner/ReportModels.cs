namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Answers which models a provider offers on a runner's computer.
/// </summary>
public sealed record ReportModels : IRequest<Done>
{
    /// <summary>The question answered.</summary>
    public required string QueryId { get; init; }

    /// <summary>The models, or why there are none.</summary>
    public required ModelList Models { get; init; }
}
