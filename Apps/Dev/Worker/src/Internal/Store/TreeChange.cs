namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A path that differs between two states.
/// </summary>
internal sealed record TreeChange
{
    /// <summary>The path.</summary>
    public required string Path { get; init; }

    /// <summary>The mode git has of it in the newer state.</summary>
    public required string Mode { get; init; }

    /// <summary>The blob it holds there, or the commit of a product of others.</summary>
    public required string Blob { get; init; }

    /// <summary>Whether it is gone there.</summary>
    public bool IsDeleted => Mode == "000000";

    /// <summary>Whether it is a file there, rather than a link or a product of others.</summary>
    public bool IsFile => Mode.StartsWith("100", StringComparison.Ordinal);

    /// <summary>Whether it is a repository of its own there.</summary>
    public bool IsRepository => Mode == "160000";
}

/// <summary>
/// Compares states.
/// </summary>
internal static class TreeChangeExtensions
{
    extension(IGit git)
    {
        /// <summary>Gets what differs between two states, each renamed file as one gone and one come.</summary>
        /// <param name="space">The suite.</param>
        /// <param name="directory">The repository.</param>
        /// <param name="from">The older commit or tree.</param>
        /// <param name="to">The newer.</param>
        /// <param name="cancellation">Cancels the request.</param>
        /// <returns>What differs.</returns>
        public async Task<IReadOnlyList<TreeChange>> Changes(SuiteSpace space, string directory, string from, string to, CancellationToken cancellation = default)
            => Parse(await git.Run(space, new GitCall { Directory = directory, Arguments = ["diff-tree", "-r", "-z", "--raw", "--no-renames", "--no-abbrev", $"{from}^{{tree}}", $"{to}^{{tree}}"] }, cancellation));
    }

    /// <summary>Reads what git lists with <c>--raw -z</c>.</summary>
    /// <param name="listed">What it wrote.</param>
    /// <returns>What differs.</returns>
    public static IReadOnlyList<TreeChange> Parse(string listed)
    {
        List<TreeChange> changes = [];
        string[] parts = listed.Split('\0');

        for (int index = 0; index + 1 < parts.Length; index += 2)
        {
            string[] facts = parts[index].Split(' ');
            changes.Add(new() { Path = parts[index + 1], Mode = facts[1], Blob = facts[3] });
        }

        return changes;
    }
}
