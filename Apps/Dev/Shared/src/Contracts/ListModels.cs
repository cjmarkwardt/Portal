namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The models a provider offers on the server.
/// </summary>
public sealed record ListModels : IRequest<ModelList>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>The model server of local models.</summary>
    public string? Server { get; init; }
}
