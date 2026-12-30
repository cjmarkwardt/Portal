namespace Markwardt.Portal.Dev.Shared;

/// <summary>Takes a step of signing an engine in or out.</summary>
public sealed record EngineAccount : IRequest<ProviderState>
{
    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }

    /// <summary>The step.</summary>
    public ProviderAction Action { get; init; } = ProviderAction.Check;

    /// <summary>The code the provider gave, when the step asks for one.</summary>
    public string? Code { get; init; }
}
