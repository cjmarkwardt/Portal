namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The models a provider offers on a registered runner of the viewer.
/// </summary>
public sealed record ListLocalModels : IRequest<ModelList>
{
    /// <summary>The registered runner.</summary>
    public required string RunnerId { get; init; }

    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>The model server of local models.</summary>
    public string? Server { get; init; }

    /// <summary>The engine being edited.</summary>
    public string? EngineId { get; init; }

    /// <summary>A key to use instead of the saved one; empty for the subscription, null for what the engine has.</summary>
    public string? ApiKey { get; init; }

    /// <summary>The engine whose sign-in a new engine is to share, or null.</summary>
    public string? SignInOf { get; init; }
}
