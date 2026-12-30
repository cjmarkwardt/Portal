namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// One file of a state, as git names it.
/// </summary>
internal sealed record TreeEntry
{
    /// <summary>Its path in the product.</summary>
    public required string Path { get; init; }

    /// <summary>Its mode.</summary>
    public required string Mode { get; init; }

    /// <summary>Its content.</summary>
    public required string Blob { get; init; }
}
