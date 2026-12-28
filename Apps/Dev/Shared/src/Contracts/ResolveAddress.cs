namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Asks what an address of the web app names, whether it is the readable one or has permanent identifiers.
/// </summary>
public sealed record ResolveAddress : IRequest<ResolvedAddress>
{
    /// <summary>The path within Dev, without its query.</summary>
    public required string Path { get; init; }
}
