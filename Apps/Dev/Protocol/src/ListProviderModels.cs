namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// The models a provider offers on the server.
/// </summary>
public sealed record ListProviderModels : IRequest<ModelList>
{
    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>A key.</summary>
    public string? ApiKey { get; init; }

    /// <summary>The model server of local models.</summary>
    public string? Server { get; init; }
}
