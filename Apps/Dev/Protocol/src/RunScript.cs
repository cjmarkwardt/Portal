namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Runs a script of a release in isolation; reported as events.
/// </summary>
public sealed record RunScript : IRequest<Done>
{
    /// <summary>The identifier.</summary>
    public required string JobId { get; init; }

    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The folder within <see cref="Folder" /> the script runs in.</summary>
    public required string Name { get; init; }

    /// <summary>The state the script's folder holds, or null when <see cref="Folder" /> has that folder too.</summary>
    public ProductSource? Source { get; init; }

    /// <summary>A folder of this computer holding the folders of what the script uses.</summary>
    public required string Folder { get; init; }

    /// <summary>The other folders within it.</summary>
    public IReadOnlyList<string> Uses { get; init; } = [];

    /// <summary>The script, relative to the folder it runs in.</summary>
    public required string Script { get; init; }

    /// <summary>The release's version.</summary>
    public string? Version { get; init; }

    /// <summary>Variables, which are masked in what is reported.</summary>
    public IReadOnlyDictionary<string, string>? Secrets { get; init; }

    /// <summary>A folder of this computer for the files the script hands back.</summary>
    public required string OutputFolder { get; init; }

    /// <summary>The change the files are of when they are not merged, so that nothing made from them is shared.</summary>
    public string? ChangeId { get; init; }

    /// <summary>
    /// Whether this is a Deploy, which runs a script that is its own folder's only file beside <see cref="Name" />, with
    /// the standard tools, no Setup and a package cache of its own.
    /// </summary>
    public bool IsDeploy { get; init; } = false;
}
