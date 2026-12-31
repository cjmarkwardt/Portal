namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Makes a personal access token for git, which is shown once.
/// </summary>
public sealed record CreateGitToken : IRequest<TextResult>
{
    /// <summary>What it is for.</summary>
    public required string Name { get; init; }
}
