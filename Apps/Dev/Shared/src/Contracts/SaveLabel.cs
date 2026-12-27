namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds or edits a label.
/// </summary>
public sealed record SaveLabel : IRequest<IdResult>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The label; an empty identifier adds one.</summary>
    public required Label Label { get; init; }
}
