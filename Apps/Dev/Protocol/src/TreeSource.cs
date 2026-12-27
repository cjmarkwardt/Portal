namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// A product's state to copy.
/// </summary>
public sealed record TreeSource
{
    /// <summary>The folder to put it in.</summary>
    public required string Name { get; init; }

    /// <summary>The state.</summary>
    public required TreeRef Tree { get; init; }
}
