namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets up the server's providers, and says how they are.
/// </summary>
public sealed record ManageProviders : IRequest<ProviderList>
{
    /// <summary>What to do.</summary>
    public ProviderAction Action { get; init; } = ProviderAction.Check;

    /// <summary>With which provider.</summary>
    public ProviderKind Provider { get; init; } = ProviderKind.Claude;

    /// <summary>The code of a sign-in.</summary>
    public string? Code { get; init; }
}
