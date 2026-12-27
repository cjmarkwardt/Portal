namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets labels.
/// </summary>
public sealed record SetLabels : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The labels.</summary>
    public IReadOnlyList<string> LabelIds { get; init; } = [];
}
