namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Saves a product's AI defaults.
/// </summary>
public sealed record SaveProductDefaults : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The defaults.</summary>
    public required AiDefaults Defaults { get; init; }
}
