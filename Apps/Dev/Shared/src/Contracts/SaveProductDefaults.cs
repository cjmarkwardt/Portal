namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Saves a product's default engine.
/// </summary>
public sealed record SaveProductDefaults : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The engine, one of the server's, or null for the suite's.</summary>
    public string? EngineId { get; init; }
}
