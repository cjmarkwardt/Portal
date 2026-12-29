namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Installs the providers' tools on the server, and says which are there.
/// </summary>
public sealed record ManageProviders : IRequest<ProviderList>
{
    /// <summary>What to do.</summary>
    public ProviderAction Action { get; init; } = ProviderAction.Check;

    /// <summary>With which provider.</summary>
    public ProviderKind Provider { get; init; } = ProviderKind.Claude;
}
