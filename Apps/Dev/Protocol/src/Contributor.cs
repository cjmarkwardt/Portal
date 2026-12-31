namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Who is credited in git history.
/// </summary>
public sealed record Contributor
{
    /// <summary>The name, which Dev fills with the account's identifier.</summary>
    public required string Name { get; init; }

    /// <summary>The email address, which Dev fills with the account's identifier too.</summary>
    public required string Email { get; init; }
}
