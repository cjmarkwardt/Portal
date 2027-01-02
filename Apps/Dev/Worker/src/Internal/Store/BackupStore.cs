namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Copies a suite's repositories out as ordinary bare git repositories, with their Git LFS content, and back. Only what
/// is not there yet is written, as the name of a pack, an object or large content says what it holds.
/// </summary>
internal interface IBackupStore
{
    /// <summary>
    /// Copies them into a folder of this computer, while work in the suite goes on. A folder that a backup cut off left
    /// is completed.
    /// </summary>
    /// <param name="space">The suite, whose files are on this computer.</param>
    /// <param name="destination">The folder.</param>
    /// <param name="previous">An earlier backup to share what it has with.</param>
    /// <param name="cancellation">Cancels the backup.</param>
    /// <returns>A task that completes once they are there.</returns>
    Task BackUp(SuiteSpace space, string destination, string? previous = null, CancellationToken cancellation = default);

    /// <summary>Restores them from such a folder.</summary>
    /// <param name="space">The suite, whose files are on this computer.</param>
    /// <param name="source">The folder.</param>
    /// <param name="cancellation">Cancels the restore.</param>
    /// <returns>A task that completes once they are back.</returns>
    Task Restore(SuiteSpace space, string source, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="host">This computer.</param>
/// <param name="files">Copies and links files.</param>
/// <param name="removals">Holds off what removes files.</param>
internal sealed class BackupStore(IGit git, IMachine host, IFileKeeper files, IRemovalGate removals) : IBackupStore
{
    private readonly string readme = """
        # Backup of a Dev suite

        Each folder of `repos/` is an ordinary bare git repository of one product, named by the product's identifier.
        Its branches `lines/...` are the product's lines and `changes/...` the changes.

            git lfs install
            git clone repos/<id>.git
            git -C <id> switch lines/<line>

        Binary files are kept with Git LFS, their content inside each repository, so Git LFS must be installed
        before cloning.
        """;

    private readonly string[] contents = ["objects", Path.Combine("lfs", "objects")];

    /// <inheritdoc />
    public async Task BackUp(SuiteSpace space, string destination, string? previous = null, CancellationToken cancellation = default)
    {
        Require(space);
        string source = Path.Combine(space.Root, "repos");
        string target = Path.Combine(destination, "repos");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(target);
        using IDisposable held = await removals.Hold(space, cancellation);
        List<(string Name, bool IsBegun)> noted = [];

        // All that the references name by now is there and is not removed meanwhile, so it is found however long this takes.
        using (await space.Lock(cancellation))
        {
            foreach (string name in Names(source))
            {
                bool isBegun = Directory.Exists(Path.Combine(target, name));
                await Note(space, Path.Combine(source, name), Path.Combine(target, name), cancellation);
                noted.Add((name, isBegun));
            }
        }

        foreach (string gone in Names(target).Except(noted.Select(item => item.Name)))
        {
            Directory.Delete(Path.Combine(target, gone), true);
        }

        foreach ((string name, bool isBegun) in noted)
        {
            string repository = Path.Combine(source, name);
            string backup = Path.Combine(target, name);

            try
            {
                await Task.Run(() => Copy(repository, backup, previous is null ? null : Path.Combine(previous, "repos", name), cancellation), cancellation);

                if (isBegun)
                {
                    await Task.Run(() => Clear(backup, repository, cancellation), cancellation);
                }
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                // A product is deleted under the lock, so after it either all of it is there or nothing.
                using IDisposable locked = await space.Lock(cancellation);

                if (Directory.Exists(repository))
                {
                    throw;
                }

                Directory.Delete(backup, true);
            }
        }

        await File.WriteAllTextAsync(Path.Combine(destination, "README.md"), readme + "\n", cancellation);
    }

    /// <inheritdoc />
    public async Task Restore(SuiteSpace space, string source, CancellationToken cancellation = default)
    {
        Require(space);
        string repositories = Path.Combine(source, "repos");

        if (!Directory.Exists(repositories))
        {
            throw new WorkerException($"There is no backup in {source}.");
        }

        using IDisposable held = await removals.Hold(space, cancellation);
        using IDisposable locked = await space.Lock(cancellation);

        // Copies and prepared updates hold what came after the backup, and are made again from the restored branches.
        await space.Machine.Shell("chmod -R u+w \"$1/copies\" \"$1/shared\" \"$1/prepared\" 2>/dev/null; rm -rf \"$1/copies\" \"$1/gits\" \"$1/shared\" \"$1/prepared\" \"$1/updates\"", [space.Root], cancellation);

        foreach (string name in Names(repositories))
        {
            string backup = Path.Combine(repositories, name);
            string target = space.Repository(name[..^4]);

            // The references come between, so that whatever they are when this is cut off, what they name is there.
            await Task.Run(
                () =>
                {
                    Copy(backup, target, null, cancellation);
                    Refer(backup, target);
                    Clear(target, backup, cancellation);
                },
                cancellation);
            await git.Run(space, new GitCall { Directory = target, Arguments = ["rev-parse", "--git-dir"] }, cancellation);
        }
    }

    // Only the server's suites are backed up, which are plain folders.
    private void Require(SuiteSpace space)
    {
        if (space.Machine != host)
        {
            throw new WorkerException("Only a suite kept on this computer is backed up or restored.");
        }
    }

    private List<string> Names(string folder)
        => [.. Directory.EnumerateDirectories(folder, "*.git").Select(path => Path.GetFileName(path))];

    private async Task Note(SuiteSpace space, string repository, string backup, CancellationToken cancellation)
    {
        Prepare(backup);
        files.Copy(Path.Combine(repository, "HEAD"), Path.Combine(backup, "HEAD"));
        files.Copy(Path.Combine(repository, "config"), Path.Combine(backup, "config"));
        await using FileStream references = File.Create(Path.Combine(backup, "packed-refs"));
        await references.WriteAsync("# pack-refs with: sorted \n"u8.ToArray(), cancellation);
        await references.FlushAsync(cancellation);
        await git.Run(space, new GitCall { Directory = repository, Arguments = ["for-each-ref", "--format=%(objectname) %(refname)"], Output = references }, cancellation);
    }

    // Git needs these folders even when they are empty.
    private void Prepare(string repository)
    {
        foreach (string folder in (string[])["refs/heads", "refs/tags", "objects/info", "objects/pack"])
        {
            Directory.CreateDirectory(Path.Combine(repository, folder));
        }
    }

    private void Copy(string from, string to, string? previous, CancellationToken cancellation)
    {
        foreach (string file in Files(from))
        {
            cancellation.ThrowIfCancellationRequested();
            files.Keep(Path.Combine(from, file), Path.Combine(to, file), previous is null ? null : Path.Combine(previous, file));
        }
    }

    private IEnumerable<string> Files(string repository)
    {
        string packs = Path.Combine("objects", "pack");

        // Git writes the index of a pack last, so a pack that has one is whole.
        foreach (string index in Found(repository, packs).Where(file => file.EndsWith(".idx", StringComparison.Ordinal)))
        {
            foreach (string kind in (string[])[".pack", ".rev", ".bitmap", ".mtimes", ".idx"])
            {
                string file = Path.ChangeExtension(index, kind);

                if (kind is ".pack" or ".idx" || File.Exists(Path.Combine(repository, file)))
                {
                    yield return file;
                }
            }
        }

        foreach (string folder in contents)
        {
            foreach (string file in Found(repository, folder).Where(file => Path.GetFileName(file) is { Length: 38 or 62 or 64 } name && name.All(char.IsAsciiHexDigitLower)))
            {
                yield return file;
            }
        }
    }

    private IEnumerable<string> Found(string repository, string folder)
    {
        string path = Path.Combine(repository, folder);
        return Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(repository, file)) : [];
    }

    private void Refer(string backup, string target)
    {
        Prepare(target);

        foreach (string name in (string[])["config", "packed-refs", "HEAD"])
        {
            if (File.Exists(Path.Combine(backup, name)))
            {
                files.Copy(Path.Combine(backup, name), Path.Combine(target, name));
            }
            else
            {
                File.Delete(Path.Combine(target, name));
            }
        }

        // One in a file of its own goes before the same in the list.
        Directory.Delete(Path.Combine(target, "refs"), true);

        // What git worked out about the commits there were, which it does without.
        Directory.Delete(Path.Combine(target, "objects", "info"), true);
        Prepare(target);

        foreach (string file in Found(backup, "refs"))
        {
            files.Keep(Path.Combine(backup, file), Path.Combine(target, file));
        }
    }

    // Removes what the other repository has no longer, and what a copy cut off left.
    private void Clear(string repository, string other, CancellationToken cancellation)
    {
        foreach (string file in contents.SelectMany(folder => Found(repository, folder)))
        {
            cancellation.ThrowIfCancellationRequested();

            if (!File.Exists(Path.Combine(other, file)))
            {
                File.Delete(Path.Combine(repository, file));
            }
        }
    }
}
