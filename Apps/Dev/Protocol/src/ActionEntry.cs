namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// An action people run by hand.
/// </summary>
public sealed record ActionEntry
{
    /// <summary>Gets its name, which is its own within the file.</summary>
    public required string Name { get; init; }

    /// <summary>Gets its script, relative to the root of the product's files.</summary>
    public required string Script { get; init; }
}
