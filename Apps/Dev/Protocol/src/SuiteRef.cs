namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Which suite, and where it is stored.
/// </summary>
public sealed record SuiteRef
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Its folder on the server.</summary>
    public required string Location { get; init; }
}
