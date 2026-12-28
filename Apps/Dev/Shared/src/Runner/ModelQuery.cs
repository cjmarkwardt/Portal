namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Asks a runner which models a provider offers on its computer.
/// </summary>
public sealed record ModelQuery
{
    /// <summary>The identifier the answer gives.</summary>
    public required string Id { get; init; }

    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>A key.</summary>
    public string? ApiKey { get; init; }

    /// <summary>The model server of local models.</summary>
    public string? Server { get; init; }

    /// <summary>The computer's name, for a problem to call it.</summary>
    public required string Place { get; init; }
}
