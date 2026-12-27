namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Removes a label.
/// </summary>
public sealed record RemoveLabel : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The label.</summary>
    public required string LabelId { get; init; }
}
