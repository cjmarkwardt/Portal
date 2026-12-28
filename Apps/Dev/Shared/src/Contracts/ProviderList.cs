namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The providers that sign in on the server.
/// </summary>
public sealed record ProviderList
{
    /// <summary>The providers.</summary>
    public IReadOnlyList<ProviderState> Providers { get; init; } = [];
}
