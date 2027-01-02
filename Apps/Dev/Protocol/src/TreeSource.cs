namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// A state of a product that a job is given.
/// </summary>
public sealed record TreeSource
{
    /// <summary>The folder to put it in.</summary>
    public required string Name { get; init; }

    /// <summary>The line it is of.</summary>
    public required string LineId { get; init; }

    /// <summary>The state.</summary>
    public required TreeRef Tree { get; init; }
}
