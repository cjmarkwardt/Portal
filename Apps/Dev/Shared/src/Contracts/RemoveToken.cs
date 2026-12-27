namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Revokes a token.
/// </summary>
public sealed record RemoveToken : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The token.</summary>
    public required string TokenId { get; init; }
}
