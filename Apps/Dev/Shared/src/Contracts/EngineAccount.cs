namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Signs an engine's subscription in or out, and says how it is.
/// </summary>
public sealed record EngineAccount : IRequest<ProviderState>
{
    /// <summary>The suite, or empty for a local engine edited on the Runner page.</summary>
    public string SuiteId { get; init; } = string.Empty;

    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }

    /// <summary>What to do.</summary>
    public ProviderAction Action { get; init; } = ProviderAction.Check;

    /// <summary>The code of a sign-in.</summary>
    public string? Code { get; init; }
}
