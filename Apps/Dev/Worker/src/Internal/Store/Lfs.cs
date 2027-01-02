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

    /// <summary>
    /// Gets what git is to be run with where it writes or reads files of a copy, so that it finds their contents and notes
    /// which pointers it wrote.
    /// </summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="noted">The file to note them in, for <see cref="Materialize" />, or null when none are written.</param>
    /// <returns>The variables.</returns>
    IReadOnlyDictionary<string, string> Variables(SuiteSpace space, string productId, string? noted = null);

    /// <summary>Puts the content of each pointer git noted in its place, sharing disk space where the file system can.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product whose files they are.</param>
    /// <param name="folder">The folder git wrote them in.</param>
    /// <param name="noted">The file they are noted in, which is gone afterwards.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once the files are whole.</returns>
    Task Materialize(SuiteSpace space, string productId, string folder, string noted, CancellationToken cancellation = default);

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

    /// <summary>Gets which of some blobs are pointers.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="directory">The repository.</param>
    /// <param name="blobs">The blobs, of which some need not be there.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>By blob, what each points to.</returns>
    Task<IReadOnlyDictionary<string, LfsObject>> Find(SuiteSpace space, string directory, IReadOnlyCollection<string> blobs, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
internal sealed class Lfs(IGit git) : ILfs
{
    // A pointer is well under this, and nothing larger is looked into.
    private readonly int pointerLimit = 1024;

    private readonly Regex pointer = new(@"^version https://git-lfs\.github\.com/spec/v1\n(?:ext-[^\n]*\n)*oid sha256:([0-9a-f]{64})\nsize ([0-9]+)\n?$", RegexOptions.Compiled);

    // What a file holds is noted on the file with its size and time, so that one unaltered since, or only moved, is not
    // read again. Git is not read from either: closing its pipe stops it from reading the file a second time.
    private readonly string filter = """
        if [ "$1" = smudge ]; then
          [ -z "${DEV_LFS_NOTED:-}" ] || printf '%s\0' "$2" >> "$DEV_LFS_NOTED"
          exec cat
        fi
        file=$2
        if [ ! -f "$file" ] || [ -L "$file" ]; then exec cat; fi
        exec 0</dev/null
        size=$(stat -c %s -- "$file") || exit 1
        if [ "$size" = 0 ]; then exit 0; fi
        if [ "$size" -lt 1024 ] && [ "$(head -n1 -- "$file" | tr -d '\0')" = 'version https://git-lfs.github.com/spec/v1' ]; then exec cat -- "$file"; fi
        stamp=$(stat -c '%s-%.9Y' -- "$file") || exit 1
        known=$(getfattr --only-values -n user.dev.lfs -- "$file" 2>/dev/null) || known=
        id=${known#"$stamp "}
        if [ -z "$known" ] || [ "$id" = "$known" ] || [ "${#id}" != 64 ] || [ ! -f "$DEV_LFS_STORE/objects/$(printf %.2s "$id")/$(printf %.4s "$id" | cut -c3-4)/$id" ]; then
          mkdir -p "$DEV_LFS_STORE/arriving" || exit 1
          kept="$DEV_LFS_STORE/arriving/clean-$$"
          cp --reflink=auto -- "$file" "$kept" || { rm -f "$kept"; exit 1; }
          size=$(stat -c %s -- "$kept")
          id=$(sha256sum < "$kept" | cut -c1-64)
          folder="$DEV_LFS_STORE/objects/$(printf %.2s "$id")/$(printf %.4s "$id" | cut -c3-4)"
          if [ -f "$folder/$id" ]; then rm -f "$kept"; else mkdir -p "$folder" && chmod 644 "$kept" && mv "$kept" "$folder/$id" || exit 1; fi
          setfattr -n user.dev.lfs -v "$stamp $id" -- "$file" 2>/dev/null
        fi
        printf 'version https://git-lfs.github.com/spec/v1\noid sha256:%s\nsize %s\n' "$id" "$size"
        """;

    private readonly string materialize = """
        cd "$2" || exit 1
        [ -f "$3" ] || exit 0
        xargs -0 -r sh -c 'store=$0; for file; do
          [ -f "$file" ] && [ ! -L "$file" ] || continue
          [ "$(head -c 42 -- "$file" | tr -d "\0")" = "version https://git-lfs.github.com/spec/v1" ] || continue
          id=$(sed -n "s/^oid sha256:\([0-9a-f]\{64\}\)\$/\1/p" "$file")
          [ -n "$id" ] || continue
          object="$store/objects/$(printf %.2s "$id")/$(printf %.4s "$id" | cut -c3-4)/$id"
          [ -f "$object" ] || continue
          mode=644; [ -x "$file" ] && mode=755
          cp --reflink=auto --no-preserve=all "$object" "$file.dev-lfs" && chmod "$mode" "$file.dev-lfs" && mv -f "$file.dev-lfs" "$file" || exit 255
          setfattr -n user.dev.lfs -v "$(stat -c "%s-%.9Y" -- "$file") $id" -- "$file" 2>/dev/null
        done; true' "$1" < "$3" || exit 1
        rm -f "$3"
        """;

    /// <inheritdoc />
    public Task Prepare(SuiteSpace space, CancellationToken cancellation = default)
        => space.Machine.Shell("mkdir -p \"$1/repos\" \"$1/copies\" \"$1/gits\" \"$1/lines\" \"$1/shared\" \"$1/build\" \"$1/index\" \"$1/outgoing\" && { [ \"$(cat \"$1/lfs-filter\" 2>/dev/null)\" = \"$2\" ] || { printf '%s\\n' \"$2\" > \"$1/lfs-filter.$$\" && mv \"$1/lfs-filter.$$\" \"$1/lfs-filter\"; }; }", [space.Root, filter], cancellation);

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> Variables(SuiteSpace space, string productId, string? noted = null)
    {
        Dictionary<string, string> variables = new() { ["DEV_LFS_STORE"] = $"{space.Repository(productId)}/lfs" };

        if (noted is not null)
        {
            variables["DEV_LFS_NOTED"] = noted;
        }

        return variables;
    }

    /// <inheritdoc />
    public Task Materialize(SuiteSpace space, string productId, string folder, string noted, CancellationToken cancellation = default)
        => space.Machine.Shell(materialize, [$"{space.Repository(productId)}/lfs", folder, noted], cancellation);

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

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, LfsObject>> Find(SuiteSpace space, string directory, IReadOnlyCollection<string> blobs, CancellationToken cancellation = default)
    {
        Dictionary<string, LfsObject> found = [];
        StringBuilder small = new();

        // An object that is missing, or none at all, is not given a size.
        bool Take(string line)
        {
            if (line.Split(' ') is [string blob, "blob", string size] && long.Parse(size, CultureInfo.InvariantCulture) is > 120 and long bytes && bytes < pointerLimit)
            {
                small.Append(blob).Append('\n');
            }

            return true;
        }

        if (blobs.Count > 0)
        {
            await git.Parts(space, new GitCall { Directory = directory, Arguments = ["cat-file", "--batch-check"], Input = string.Concat(blobs.Distinct().Select(blob => blob + "\n")) }, "\n", Take, cancellation);
        }

        if (small.Length == 0)
        {
            return found;
        }

        string current = "";
        ArrayBufferWriter<byte> content = new();
        await using BlobStream contents = new(
            (blob, _, _) =>
            {
                current = blob;
                content.ResetWrittenCount();
                return ValueTask.CompletedTask;
            },
            (bytes, _) =>
            {
                content.Write(bytes.Span);
                return ValueTask.CompletedTask;
            },
            _ =>
            {
                if (Pointer(Encoding.UTF8.GetString(content.WrittenSpan)) is { } pointed)
                {
                    found[current] = pointed;
                }

                return ValueTask.CompletedTask;
            });
        CommandResult result = await git.Pour(space, new GitCall { Directory = directory, Arguments = ["cat-file", "--batch"], Input = small.ToString() }, contents, cancellation);
        return result.IsSuccess ? found : throw new WorkerException($"git cat-file failed: {result.Tail}");
    }
}
