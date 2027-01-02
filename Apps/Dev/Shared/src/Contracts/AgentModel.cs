namespace Markwardt.Portal.Dev.Shared;

/// <summary>What one engine behind an agent runs, which does not name the engine.</summary>
public sealed record AgentModel
{
    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>The model, or null for the provider's own choice.</summary>
    public string? Model { get; init; }

    /// <summary>The effort, or null for the provider's own choice.</summary>
    public string? Effort { get; init; }
}
