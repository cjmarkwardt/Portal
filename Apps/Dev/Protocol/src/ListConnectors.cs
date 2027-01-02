namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// The services linked to the account of a sign-in.
/// </summary>
public sealed record ListConnectors : IRequest<ConnectorList>
{
    /// <summary>The provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>The sign-in, or null for the machine's own.</summary>
    public string? SignIn { get; init; }

    /// <summary>What a problem calls the machine the worker runs on.</summary>
    public string Place { get; init; } = "the server";
}
