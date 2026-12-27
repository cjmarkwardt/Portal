namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Keeps files over 5 MB outside git: each distinct content once in a store, with a small pointer file in the repository.
/// </summary>
internal interface ILargeFiles
{
    /// <summary>Gets the size above which a file is kept in the store.</summary>
    long Threshold { get; }

    /// <summary>Makes the store and the program git stores large files with.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="cancellation">Cancels the setup.</param>
    /// <returns>A task that completes once they are there.</returns>
    Task Prepare(SuiteSpace space, CancellationToken cancellation = default);

    /// <summary>Tells git which files of a copy go through the store, which must be done before git reads the copy.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="directory">The repository of the copy.</param>
    /// <param name="workTree">The copy.</param>
    /// <param name="revisions">Other states whose large files will be taken into the copy.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once git knows.</returns>
    Task Mark(SuiteSpace space, string directory, string workTree, IReadOnlyList<string> revisions, CancellationToken cancellation = default);

    /// <summary>Puts the content of each pointer file of a folder in its place, sharing disk space where the file system can.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once the files are whole.</returns>
    Task Materialize(SuiteSpace space, string folder, CancellationToken cancellation = default);

    /// <summary>Reads a pointer.</summary>
    /// <param name="content">A file's content.</param>
    /// <returns>The checksum and size of what it points to, or null when it is no pointer.</returns>
    (string Sha256, long Size)? Pointer(string content);

    /// <summary>Gets the large files of a state.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="directory">The repository.</param>
    /// <param name="commit">The state.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>By path, what each points to.</returns>
    Task<IReadOnlyDictionary<string, (string Sha256, long Size)>> List(SuiteSpace space, string directory, string commit, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
internal sealed class LargeFiles(IGit git) : ILargeFiles
{
    private readonly string pattern = "^dev-large-file sha256:[0-9a-f]\\{64\\} [0-9]*$";

    private readonly Regex pointer = new(@"^dev-large-file sha256:([0-9a-f]{64}) ([0-9]+)\n?$", RegexOptions.Compiled);

    private readonly string clean = """
        #!/bin/sh
        store=$1
        temporary=$(mktemp "$store/.tmp.XXXXXX") || exit 1
        cat > "$temporary" || exit 1
        size=$(stat -c %s "$temporary")
        if [ "$size" -gt 5242880 ]; then
          hash=$(sha256sum "$temporary" | cut -d' ' -f1)
          if [ -f "$store/$hash" ]; then rm -f "$temporary"; else chmod 444 "$temporary" && mv -f "$temporary" "$store/$hash" || exit 1; fi
          printf 'dev-large-file sha256:%s %s\n' "$hash" "$size"
        else
          cat "$temporary"; rm -f "$temporary"
        fi
        """;

    private readonly string materialize = """
        cd "$2" || exit 1
        find . -type f -size -200c ! -path '*/.git/*' -exec grep -l '^dev-large-file sha256:' {} + | while IFS= read -r file; do
          hash=$(sed -n '1s/^dev-large-file sha256:\([0-9a-f]\{64\}\) [0-9]*$/\1/p' "$file")
          [ -n "$hash" ] && [ -f "$1/$hash" ] || continue
          mode=644; [ -x "$file" ] && mode=755
          rm -f "$file" && cp --reflink=auto "$1/$hash" "$file" && chmod "$mode" "$file" || exit 1
        done
        """;

    /// <inheritdoc />
    public long Threshold => 5 * 1024 * 1024;

    /// <inheritdoc />
    public Task Prepare(SuiteSpace space, CancellationToken cancellation = default)
        => space.Machine.Shell("mkdir -p \"$1/large\" \"$1/tools\" \"$1/repos\" \"$1/copies\" \"$1/gits\" \"$1/shared\" \"$1/build\" \"$1/index\" && printf '%s\\n' \"$2\" > \"$1/tools/clean.sh\"", [space.Root, clean], cancellation);

    /// <inheritdoc />
    public async Task Mark(SuiteSpace space, string directory, string workTree, IReadOnlyList<string> revisions, CancellationToken cancellation = default)
    {
        HashSet<string> paths = [.. (await space.Machine.Shell("cd \"$1\" && find . -type f -size +5242880c ! -path '*/.git/*' -printf '%P\\0'", [workTree], cancellation)).Split('\0', StringSplitOptions.RemoveEmptyEntries)];
        CommandResult indexed = await git.Try(space, new GitCall { Directory = directory, WorkTree = workTree, Arguments = ["grep", "--cached", "-l", "-z", "-e", pattern] }, cancellation);
        paths.UnionWith(indexed.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries));

        foreach (string revision in revisions)
        {
            paths.UnionWith((await List(space, directory, revision, cancellation)).Keys);
        }

        using MemoryStream content = new(Encoding.UTF8.GetBytes(string.Concat(paths.Where(path => !path.Contains('\n')).Select(path => $"{Pattern(path)} filter=devlarge -text -diff -merge\n"))));
        await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", "mkdir -p \"$1/info\" && cat > \"$1/info/attributes\"", "sh", directory], Input = content }, cancellation);
    }

    /// <inheritdoc />
    public Task Materialize(SuiteSpace space, string folder, CancellationToken cancellation = default)
        => space.Machine.Shell(materialize, [space.Large, folder], cancellation);

    /// <inheritdoc />
    public (string Sha256, long Size)? Pointer(string content)
        => pointer.Match(content) is { Success: true } match ? (match.Groups[1].Value, long.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)) : null;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, (string Sha256, long Size)>> List(SuiteSpace space, string directory, string commit, CancellationToken cancellation = default)
    {
        CommandResult result = await git.Try(space, new GitCall { Directory = directory, Arguments = ["grep", "-z", "-e", pattern, commit] }, cancellation);
        Dictionary<string, (string Sha256, long Size)> files = [];

        foreach (Match match in Regex.Matches(result.Output, $"{Regex.Escape(commit)}:([^\0]*)\0(dev-large-file sha256:[0-9a-f]{{64}} [0-9]+)\n"))
        {
            files[match.Groups[1].Value] = Pointer(match.Groups[2].Value)!.Value;
        }

        return files;
    }

    // A pattern of one path, anchored at the root, with what would be a wildcard escaped and the whole quoted.
    private string Pattern(string path)
    {
        string escaped = Regex.Replace(path, @"[\\*?\[]", "\\$0");
        return $"\"/{escaped.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
    }
}
