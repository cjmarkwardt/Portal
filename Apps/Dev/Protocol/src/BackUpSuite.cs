namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Copies a suite's repositories and large files into a folder, as ordinary git repositories and plain files.
/// </summary>
public sealed record BackUpSuite : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The folder.</summary>
    public required string Destination { get; init; }

    /// <summary>An earlier backup whose unchanged large files are shared with this one, where its drive can.</summary>
    public string? Previous { get; init; }
}
