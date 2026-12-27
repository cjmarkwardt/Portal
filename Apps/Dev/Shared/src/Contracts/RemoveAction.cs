namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Removes an action.
/// </summary>
public sealed record RemoveAction : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The action.</summary>
    public required string ActionId { get; init; }
}
