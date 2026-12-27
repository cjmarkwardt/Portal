namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's settings.
/// </summary>
public sealed record GetSuiteSettings : IRequest<SuiteSettings>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
