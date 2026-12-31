namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Revokes one of the viewer's personal access tokens.
/// </summary>
public sealed record RevokeGitToken : IRequest<Done>
{
    /// <summary>The token.</summary>
    public required string TokenId { get; init; }
}
