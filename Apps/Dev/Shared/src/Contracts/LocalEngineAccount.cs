namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Signs a local engine's subscription in or out on its runner, and says how it is.
/// </summary>
public sealed record LocalEngineAccount : IRequest<ProviderState>
{
    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }

    /// <summary>What to do.</summary>
    public ProviderAction Action { get; init; } = ProviderAction.Check;

    /// <summary>The code of a sign-in.</summary>
    public string? Code { get; init; }
}
