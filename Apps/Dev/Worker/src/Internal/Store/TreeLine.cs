namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// One line of <c>git ls-tree -l -z</c>.
/// </summary>
internal sealed record TreeLine
{
    /// <summary>Reads a line.</summary>
    /// <param name="line">The line.</param>
    /// <returns>What it says.</returns>
    public static TreeLine Parse(string line)
    {
        int tab = line.IndexOf('\t', StringComparison.Ordinal);
        string[] parts = line[..tab].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return new TreeLine { Mode = parts[0], Type = parts[1], Object = parts[2], Size = long.TryParse(parts[3], CultureInfo.InvariantCulture, out long size) ? size : 0, Path = line[(tab + 1)..] };
    }

    /// <summary>Its mode.</summary>
    public required string Mode { get; init; }

    /// <summary>What it is: a blob, a tree or a commit of another repository.</summary>
    public required string Type { get; init; }

    /// <summary>The object.</summary>
    public required string Object { get; init; }

    /// <summary>The size of a blob.</summary>
    public required long Size { get; init; }

    /// <summary>Its path.</summary>
    public required string Path { get; init; }

    /// <summary>Gets whether it is a file, a symbolic link included.</summary>
    public bool IsFile => Type == "blob";
}
