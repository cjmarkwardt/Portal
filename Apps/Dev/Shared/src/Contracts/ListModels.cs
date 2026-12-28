namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The models a provider offers, on the server or on one of the person's computers.
/// </summary>
public sealed record ListModels : IRequest<ModelList>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>The model server of local models.</summary>
    public string? Server { get; init; }

    /// <summary>The engine being edited, whose saved API key is used.</summary>
    public string? EngineId { get; init; }

    /// <summary>A key to use instead of the saved one; empty for the subscription, null for what the engine has.</summary>
    public string? ApiKey { get; init; }

    /// <summary>The computer of a local engine, whose provider is asked, or null for the server.</summary>
    public string? ComputerId { get; init; }
}
