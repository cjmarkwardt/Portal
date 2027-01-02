namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Takes in the states runners push. What is pushed is a whole tree rather than files looked at one by one, so it is
/// checked here before anything refers to it.
/// </summary>
internal interface IPushStore
{
    /// <summary>Takes a pushed state in and keeps it beside its change, in place of the one before.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The state.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The contents it names that must still be sent.</returns>
    /// <exception cref="WorkerException">It is not what a runner may push.</exception>
    Task<PushReceived> Take(SuiteSpace space, TakePush request, CancellationToken cancellation = default);

    /// <summary>Keeps a content that arrived.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The content.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is kept.</returns>
    /// <exception cref="WorkerException">It is not the content it says it is.</exception>
    Task Keep(SuiteSpace space, KeepLfs request, CancellationToken cancellation = default);

    /// <summary>Gets the files of a pushed state, on top of what a change has now.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="commit">The pushed commit.</param>
    /// <param name="onto">The commit to have them on.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The tree, which no commit holds yet.</returns>
    /// <exception cref="WorkerException">They do not fit, or not all of it arrived.</exception>
    Task<string> Tree(SuiteSpace space, string productId, string commit, string onto, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="repositories">The repositories.</param>
/// <param name="git">Runs git.</param>
/// <param name="names">Says which files are kept by pointer.</param>
/// <param name="lfs">Git LFS.</param>
/// <param name="trees">Makes states.</param>
internal sealed class PushStore(IRepositoryStore repositories, IGit git, ILfsNames names, ILfs lfs, ITreeWriter trees) : IPushStore
{
    private readonly long sizeLimit = 2L * 1024 * 1024 * 1024;

    /// <inheritdoc />
    public async Task<PushReceived> Take(SuiteSpace space, TakePush request, CancellationToken cancellation = default)
    {
        string productId = request.ProductId.AsId();
        string commit = request.Commit.AsId();
        string start = request.Base?.AsId() ?? await repositories.Find(space, productId, $"refs/heads/changes/{request.ChangeId.AsId()}", cancellation) ?? throw new WorkerException("The change has no commit.");
        string repository = Path.GetFullPath(space.Repository(productId));
        string aside = Path.Combine(Path.GetFullPath(space.Root), "index", $"push-{Guid.NewGuid():N}");
        string reference = $"refs/pushed/{request.ChangeId.AsId()}";

        try
        {
            // Unpacked apart, with the repository's objects to build on, until it is known to be good.
            await space.Machine.Shell("git init --bare --quiet \"$1\" && printf '%s\\n' \"$2/objects\" > \"$1/objects/info/alternates\"", [aside, repository], cancellation);
            string kept = await Unpack(space, aside, request.Pack, cancellation);
            string parents = (await git.Run(space, new GitCall { Directory = aside, Arguments = ["rev-list", "--parents", "--max-count=1", "--end-of-options", commit] }, cancellation)).Trim();

            if (parents != $"{commit} {start}")
            {
                throw new WorkerException("The work sent is not built on what its job was given.");
            }

            IReadOnlyList<TreeChange> changes = await git.Changes(space, aside, start, commit, cancellation);
            await Check(space, aside, changes, cancellation);
            IReadOnlyDictionary<string, LfsObject> pointers = await lfs.Find(space, aside, [.. changes.Where(change => change.IsFile).Select(change => change.Blob)], cancellation);
            using IDisposable held = await space.Lock(cancellation);

            foreach (string extension in (string[])[".pack", ".rev", ".idx"])
            {
                string file = Path.Combine(aside, "objects", "pack", kept + extension);

                if (File.Exists(file))
                {
                    File.Move(file, Path.Combine(repository, "objects", "pack", kept + extension), true);
                }
            }

            HashSet<string> given = [.. (await names.Of(space, productId, start, cancellation: cancellation)).Values.Select(item => item.Id)];
            CommandResult before = await git.Try(space, new GitCall { Directory = repository, Arguments = ["rev-parse", "--verify", "--quiet", reference] }, cancellation);

            // What came with the last push need not come again.
            if (before.IsSuccess)
            {
                IReadOnlyList<TreeChange> last = await git.Changes(space, repository, start, before.Output.Trim(), cancellation);
                given.UnionWith((await lfs.Find(space, repository, [.. last.Where(change => change.IsFile).Select(change => change.Blob)], cancellation)).Values.Select(item => item.Id));
            }

            await git.Run(space, new GitCall { Directory = repository, Arguments = ["update-ref", reference, commit] }, cancellation);
            return new()
            {
                Wanted = [.. pointers.Values.DistinctBy(item => item.Id).Where(item => !given.Contains(item.Id) || !File.Exists(lfs.Location(space, productId, item.Id))).Select(item => new LfsFile { Id = item.Id, Size = item.Size })]
            };
        }
        finally
        {
            await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-rf", aside] }, CancellationToken.None);
        }
    }

    /// <inheritdoc />
    public async Task Keep(SuiteSpace space, KeepLfs request, CancellationToken cancellation = default)
    {
        string id;

        await using (FileStream content = File.OpenRead(request.File))
        {
            id = content.Length == request.Content.Size ? Convert.ToHexStringLower(await SHA256.HashDataAsync(content, cancellation)) : "";
        }

        if (id != request.Content.Id)
        {
            File.Delete(request.File);
            throw new WorkerException("The file arrived damaged.");
        }

        string target = lfs.Location(space, request.ProductId.AsId(), id);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(request.File, target, true);
    }

    /// <inheritdoc />
    public async Task<string> Tree(SuiteSpace space, string productId, string commit, string onto, CancellationToken cancellation = default)
    {
        string directory = space.Repository(productId);
        string start = (await git.Run(space, new GitCall { Directory = directory, Arguments = ["rev-parse", "--verify", "--end-of-options", $"{commit.AsId()}^1"] }, cancellation)).Trim();
        string tree = commit;
        string had = (await git.Run(space, new GitCall { Directory = directory, Arguments = ["rev-parse", "--verify", "--end-of-options", $"{start}^{{tree}}"] }, cancellation)).Trim();
        string has = (await git.Run(space, new GitCall { Directory = directory, Arguments = ["rev-parse", "--verify", "--end-of-options", $"{onto}^{{tree}}"] }, cancellation)).Trim();

        if (had != has)
        {
            CommandResult merged = await git.Try(space, new GitCall { Directory = directory, Arguments = [$"--attr-source={onto}", "merge-tree", "--write-tree", "--no-messages", $"--merge-base={start}", onto, commit] }, cancellation);
            tree = merged.ExitCode == 0 ? merged.Output.Trim() : throw new WorkerException("The work sent does not fit what the change has now.");
        }

        IReadOnlyList<TreeChange> changes = await git.Changes(space, directory, has, tree, cancellation);
        IReadOnlyDictionary<string, LfsObject> pointers = await lfs.Find(space, directory, [.. changes.Where(change => change.IsFile).Select(change => change.Blob)], cancellation);

        if (pointers.Values.FirstOrDefault(item => !File.Exists(lfs.Location(space, productId, item.Id))) is not null)
        {
            throw new WorkerException("Not all large files of the work arrived.");
        }

        IReadOnlyList<TreeEntry> stored = await Store(space, productId, tree, [.. changes.Where(change => change.IsFile && !pointers.ContainsKey(change.Blob))], cancellation);
        return stored.Count > 0
            ? await trees.Write(space, productId, new TreeEdit { From = tree, Entries = stored }, cancellation)
            : (await git.Run(space, new GitCall { Directory = directory, Arguments = ["rev-parse", "--verify", "--end-of-options", $"{tree}^{{tree}}"] }, cancellation)).Trim();
    }

    // Strict, so that git refuses names it would take for its own, on any kind of file system.
    private async Task<string> Unpack(SuiteSpace space, string aside, string pack, CancellationToken cancellation)
    {
        await using FileStream content = File.OpenRead(pack);
        CommandResult unpacked = await space.Machine.Run(new MachineCommand
        {
            Arguments = ["git", $"--git-dir={aside}", "-c", "core.hooksPath=/dev/null", "index-pack", "--stdin", "--strict", "--fix-thin", $"--max-input-size={sizeLimit}"],
            Environment = new Dictionary<string, string> { ["GIT_CONFIG_GLOBAL"] = "/dev/null", ["GIT_CONFIG_NOSYSTEM"] = "1", ["LC_ALL"] = "C.UTF-8" },
            Input = content
        }, cancellation);
        return unpacked.IsSuccess && Regex.Match(unpacked.Output, @"^(?:pack|keep)\t([0-9a-f]{40,64})\s*$") is { Success: true } named
            ? $"pack-{named.Groups[1].Value}"
            : throw new WorkerException($"The work sent cannot be read: {unpacked.Tail}");
    }

    private async Task Check(SuiteSpace space, string directory, IReadOnlyList<TreeChange> changes, CancellationToken cancellation)
    {
        foreach (TreeChange change in changes.Where(change => !change.IsDeleted))
        {
            if (change.IsRepository)
            {
                throw new WorkerException($"{change.Path} is a repository of its own, which a product cannot hold.");
            }

            if (change.Path.Contains('\\', StringComparison.Ordinal) || change.Path.Any(char.IsControl) || change.Path.Length > 1000)
            {
                throw new WorkerException($"'{change.Path}' cannot be the name of a file.");
            }

            change.Path.AsRelativePath();
        }

        string[] blobs = [.. changes.Where(change => change.IsFile).Select(change => change.Blob).Distinct()];

        if (blobs.Length > 0)
        {
            string sizes = await git.Run(space, new GitCall { Directory = directory, Arguments = ["cat-file", "--batch-check=%(objectsize)"], Input = string.Concat(blobs.Select(blob => blob + "\n")) }, cancellation);

            if (sizes.Split('\n', StringSplitOptions.RemoveEmptyEntries).Any(size => !long.TryParse(size, CultureInfo.InvariantCulture, out long length) || length > sizeLimit))
            {
                throw new WorkerException("A file of the work is too large.");
            }
        }
    }

    // A file altered before .gitattributes gave its kind to Git LFS was packed whole, which the repository is not to keep.
    private async Task<IReadOnlyList<TreeEntry>> Store(SuiteSpace space, string productId, string tree, IReadOnlyList<TreeChange> files, CancellationToken cancellation)
    {
        if (files.Count == 0)
        {
            return [];
        }

        string directory = space.Repository(productId);
        string[] said = (await git.Run(space, new GitCall { Directory = directory, Arguments = [$"--attr-source={tree}", "check-attr", "-z", "--stdin", "filter"], Input = string.Concat(files.Select(file => file.Path + "\0")) }, cancellation)).Split('\0');
        HashSet<string> large = [.. Enumerable.Range(0, said.Length / 3).Where(index => said[(index * 3) + 2] == "lfs").Select(index => said[index * 3])];
        List<TreeEntry> stored = [];

        foreach (TreeChange file in files.Where(file => large.Contains(file.Path)))
        {
            string arriving = Path.Combine(space.Repository(productId), "lfs", "arriving", $"{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path.GetDirectoryName(arriving)!);
            long size;
            string id;

            await using (FileStream content = new(arriving, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                await git.Run(space, new GitCall { Directory = directory, Arguments = ["cat-file", "blob", file.Blob], Output = content }, cancellation);
                content.Position = 0;
                size = content.Length;
                id = Convert.ToHexStringLower(await SHA256.HashDataAsync(content, cancellation));
            }

            if (size == 0)
            {
                File.Delete(arriving);
                continue;
            }

            string target = lfs.Location(space, productId, id);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(arriving, target, true);
            string pointer = (await git.Run(space, new GitCall { Directory = directory, Arguments = ["hash-object", "-w", "--stdin"], Input = $"version https://git-lfs.github.com/spec/v1\noid sha256:{id}\nsize {size}\n" }, cancellation)).Trim();
            stored.Add(new() { Path = file.Path, Mode = file.Mode, Blob = pointer });
        }

        return stored;
    }
}
