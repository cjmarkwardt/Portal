namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Git LFS: git keeps a small pointer for each file the repository's <c>.gitattributes</c> tracks, and the content is
/// in the product's repository, where Git LFS itself keeps it.
/// </summary>
internal interface ILfs
{
    /// <summary>Makes the folders of a suite.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="cancellation">Cancels the setup.</param>
    /// <returns>A task that completes once they are there.</returns>
    Task Prepare(SuiteSpace space, CancellationToken cancellation = default);

    /// <summary>Puts the content of each pointer of a folder in its place, sharing disk space where the file system can.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product whose files they are.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once the files are whole.</returns>
    Task Materialize(SuiteSpace space, string productId, string folder, CancellationToken cancellation = default);

    /// <summary>Reads a pointer.</summary>
    /// <param name="content">A file's content.</param>
    /// <returns>The object it points to, or null when it is no pointer.</returns>
    LfsObject? Pointer(string content);

    /// <summary>Gets where the content of an object is.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="id">The object.</param>
    /// <returns>The file in the product's repository.</returns>
    string Location(SuiteSpace space, string productId, string id);

    /// <summary>Gets the files of a state that are kept by pointer.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="directory">The repository.</param>
    /// <param name="commit">The state.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>By path, what each points to.</returns>
    Task<IReadOnlyDictionary<string, LfsObject>> List(SuiteSpace space, string directory, string commit, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
internal sealed class Lfs(IGit git) : ILfs
{
    // A pointer is well under this, and nothing larger is looked into.
    private readonly int pointerLimit = 1024;

    private readonly Regex pointer = new(@"^version https://git-lfs\.github\.com/spec/v1\n(?:ext-[^\n]*\n)*oid sha256:([0-9a-f]{64})\nsize ([0-9]+)\n?$", RegexOptions.Compiled);

    private readonly string materialize = """
        cd "$2" || exit 1
        find . -type f -size -1024c ! -path '*/.git/*' -exec grep -l '^version https://git-lfs.github.com/spec/v1$' {} + | while IFS= read -r file; do
          [ "$(head -n1 "$file")" = 'version https://git-lfs.github.com/spec/v1' ] || continue
          id=$(sed -n 's/^oid sha256:\([0-9a-f]\{64\}\)$/\1/p' "$file")
          [ -n "$id" ] || continue
          object="$1/objects/$(printf %s "$id" | cut -c1-2)/$(printf %s "$id" | cut -c3-4)/$id"
          [ -f "$object" ] || continue
          mode=644; [ -x "$file" ] && mode=755
          rm -f "$file" && cp --reflink=auto "$object" "$file" && chmod "$mode" "$file" || exit 1
        done
        """;

    /// <inheritdoc />
    public Task Prepare(SuiteSpace space, CancellationToken cancellation = default)
        => space.Machine.Shell("mkdir -p \"$1/repos\" \"$1/copies\" \"$1/gits\" \"$1/shared\" \"$1/build\" \"$1/index\"", [space.Root], cancellation);

    /// <inheritdoc />
    public Task Materialize(SuiteSpace space, string productId, string folder, CancellationToken cancellation = default)
        => space.Machine.Shell(materialize, [$"{space.Repository(productId)}/lfs", folder], cancellation);

    /// <inheritdoc />
    public LfsObject? Pointer(string content)
        => pointer.Match(content) is { Success: true } match ? new LfsObject { Id = match.Groups[1].Value, Size = long.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) } : null;

    /// <inheritdoc />
    public string Location(SuiteSpace space, string productId, string id)
        => $"{space.Repository(productId)}/lfs/objects/{id[..2]}/{id[2..4]}/{id}";

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, LfsObject>> List(SuiteSpace space, string directory, string commit, CancellationToken cancellation = default)
    {
        string tree = await git.Run(space, new GitCall { Directory = directory, Arguments = ["ls-tree", "-r", "-l", "-z", commit] }, cancellation);
        List<(string Path, string Blob)> small = [];

        foreach (string entry in tree.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            int tab = entry.IndexOf('\t', StringComparison.Ordinal);
            string[] parts = entry[..tab].Split(' ', StringSplitOptions.RemoveEmptyEntries);

            // No pointer is shorter than its three lines.
            if (parts[1] == "blob" && long.TryParse(parts[3], CultureInfo.InvariantCulture, out long size) && size > 120 && size < pointerLimit)
            {
                small.Add((entry[(tab + 1)..], parts[2]));
            }
        }

        Dictionary<string, LfsObject> files = [];

        if (small.Count == 0)
        {
            return files;
        }

        string contents = await git.Run(space, new GitCall { Directory = directory, Arguments = ["cat-file", "--batch"], Input = string.Concat(small.Select(file => file.Blob).Distinct().Select(blob => blob + "\n")) }, cancellation);
        Dictionary<string, LfsObject> objects = [];

        foreach (Match match in Regex.Matches(contents, @"^([0-9a-f]{40,64}) blob [0-9]+\n(version https://git-lfs\.github\.com/spec/v1\n(?:ext-[^\n]*\n)*oid sha256:[0-9a-f]{64}\nsize [0-9]+\n)", RegexOptions.Multiline))
        {
            objects[match.Groups[1].Value] = Pointer(match.Groups[2].Value)!;
        }

        foreach ((string path, string blob) in small)
        {
            if (objects.TryGetValue(blob, out LfsObject? pointed))
            {
                files[path] = pointed;
            }
        }

        return files;
    }
}
