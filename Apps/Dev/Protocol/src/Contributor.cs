namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Who is credited in git history.
/// </summary>
public sealed record Contributor
{
    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The email address.</summary>
    public required string Email { get; init; }
}
