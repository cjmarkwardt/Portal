namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A personal access token git logs in with.
/// </summary>
public sealed record GitToken
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>What it is for.</summary>
    public required string Name { get; init; }

    /// <summary>When it was made.</summary>
    public required DateTimeOffset Created { get; init; }
}
