namespace Markwardt.Portal.Dev.Shared;

/// <summary>Reads the models a provider lists, as a runner sees them.</summary>
public sealed record ListEngineModels : IRequest<ModelList>
{
    /// <summary>The runner.</summary>
    public required string RunnerId { get; init; }

    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>The engine they are for, when it exists.</summary>
    public string? EngineId { get; init; }

    /// <summary>A key to ask with, empty for the subscription, or null for the one kept.</summary>
    public string? ApiKey { get; init; }

    /// <summary>The engine whose sign-in to ask with.</summary>
    public string? SignInOf { get; init; }

    /// <summary>The address of the local model server.</summary>
    public string? Server { get; init; }
}
