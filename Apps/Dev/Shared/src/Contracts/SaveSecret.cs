namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds or replaces a secret.
/// </summary>
public sealed record SaveSecret : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The environment variable.</summary>
    public required string Name { get; init; }

    /// <summary>The value.</summary>
    public required string Value { get; init; }

    /// <summary>The names of the actions that get it.</summary>
    public IReadOnlyList<string> Actions { get; init; } = [];
}
