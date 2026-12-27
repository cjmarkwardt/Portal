namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Deletes a change that has not merged.
/// </summary>
public sealed record DeleteChange : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
