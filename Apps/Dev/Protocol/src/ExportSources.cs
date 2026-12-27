namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Writes the files of states into a folder.
/// </summary>
public sealed record ExportSources : IRequest<SourceManifest>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>What to write.</summary>
    public IReadOnlyList<TreeSource> Sources { get; init; } = [];

    /// <summary>The folder on the server, one subfolder per source.</summary>
    public required string Destination { get; init; }
}
