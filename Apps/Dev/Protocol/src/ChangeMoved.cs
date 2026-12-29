namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// What came of bringing a change to its line's newest state.
/// </summary>
public sealed record ChangeMoved
{
    /// <summary>Whether it was, which one with file edits of its own is not.</summary>
    public bool Moved { get; init; } = false;
}
