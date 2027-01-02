namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Asks for the content of one file of a listing, which is answered as bytes rather than as a request's answer.
/// </summary>
public sealed record ReadSource
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product whose repository holds the content.</summary>
    public required string ProductId { get; init; }

    /// <summary>The git blob, or the Git LFS object, with the content.</summary>
    public required string Object { get; init; }

    /// <summary>Whether it is a Git LFS object.</summary>
    public bool IsLfs { get; init; } = false;

    /// <summary>Where in it to start, for a Git LFS object.</summary>
    public long Offset { get; init; }
}
