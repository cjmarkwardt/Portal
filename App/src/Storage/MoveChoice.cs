namespace Markwardt.Portal;

/// <summary>
/// What is chosen once a move is through.
/// </summary>
internal sealed record MoveChoice
{
    /// <summary>Gets what it is chosen for.</summary>
    public required SpaceKey Key { get; init; }

    /// <summary>Gets the Space, or empty.</summary>
    public required string Space { get; init; }
}
