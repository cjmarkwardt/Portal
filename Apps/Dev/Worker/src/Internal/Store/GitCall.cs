namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// One call of git.
/// </summary>
internal sealed record GitCall
{
    /// <summary>The repository.</summary>
    public required string Directory { get; init; }

    /// <summary>The files worked on.</summary>
    public string? WorkTree { get; init; }

    /// <summary>The command and its arguments.</summary>
    public required IReadOnlyList<string> Arguments { get; init; }

    /// <summary>More variables.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    /// <summary>What to write to standard input.</summary>
    public string? Input { get; init; }

    /// <summary>Where standard output goes.</summary>
    public Stream? Output { get; init; }

    /// <summary>The folder Git LFS keeps content in, when it is not the repository's own.</summary>
    public string? LfsStorage { get; init; }
}
