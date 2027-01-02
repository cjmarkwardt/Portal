namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Installs or signs in a provider where the worker runs, and says how the provider is.
/// </summary>
public sealed record RunProviderAction : IRequest<ProviderState>
{
    /// <summary>What to do.</summary>
    public ProviderAction Action { get; init; } = ProviderAction.Check;

    /// <summary>With which provider.</summary>
    public ProviderKind Provider { get; init; } = ProviderKind.Claude;

    /// <summary>The sign-in acted on, or null for the machine's own.</summary>
    public string? SignIn { get; init; }

    /// <summary>The code of a sign-in.</summary>
    public string? Code { get; init; }
}
