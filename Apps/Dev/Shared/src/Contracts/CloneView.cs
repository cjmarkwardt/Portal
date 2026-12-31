namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// How a product is cloned.
/// </summary>
public sealed record CloneView
{
    /// <summary>The address git clones.</summary>
    public required string Url { get; init; }

    /// <summary>Whether git has to give a token, the source not being open to everyone.</summary>
    public required bool NeedsToken { get; init; }

    /// <summary>The viewer's tokens, which are the account's and good for every product it gets the source of.</summary>
    public IReadOnlyList<GitToken> Tokens { get; init; } = [];
}
