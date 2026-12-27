namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Copies a suite's repositories and large files out as ordinary bare git repositories and plain files, and back.
/// </summary>
internal interface IBackupStore
{
    /// <summary>Copies them into a folder of this computer.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="destination">The folder.</param>
    /// <param name="cancellation">Cancels the backup.</param>
    /// <returns>A task that completes once they are there.</returns>
    Task BackUp(SuiteSpace space, string destination, CancellationToken cancellation = default);

    /// <summary>Restores them from such a folder.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="source">The folder.</param>
    /// <param name="cancellation">Cancels the restore.</param>
    /// <returns>A task that completes once they are back.</returns>
    Task Restore(SuiteSpace space, string source, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="large">Keeps large files.</param>
/// <param name="host">This computer.</param>
internal sealed class BackupStore(IGit git, ILargeFiles large, IMachine host) : IBackupStore
{
    private readonly string readme = """
        # Backup of a Dev suite

        Each folder of `repos/` is an ordinary bare git repository of one product, named by the product's identifier.
        Its branches `lines/...` are the product's lines and `changes/...` the changes.

            git clone repos/<id>.git
            git -C <id> switch lines/<line>

        Files over 5 MB are not in git. The repository holds a small pointer file in their place:

            dev-large-file sha256:<checksum> <size>

        The content is the file `large/<checksum>`; copy it over the pointer file.
        """;

    /// <inheritdoc />
    public async Task BackUp(SuiteSpace space, string destination, CancellationToken cancellation = default)
    {
        string repositories = Path.Combine(destination, "repos");
        string store = Path.Combine(destination, "large");
        Directory.CreateDirectory(repositories);
        Directory.CreateDirectory(store);
        string[] names = (await space.Machine.Shell("ls -1 \"$1/repos\" 2>/dev/null; true", [space.Root], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        foreach (string name in names)
        {
            string temporary = $"{space.Root}/index/backup-{Guid.NewGuid():N}";
            string partial = Path.Combine(repositories, $".{name}.partial");
            string target = Path.Combine(repositories, name);

            try
            {
                await space.Machine.Shell("mkdir -p \"$(dirname \"$2\")\" && git clone --quiet --mirror --no-hardlinks \"$1\" \"$2\" && git --git-dir=\"$2\" config --remove-section remote.origin", [$"{space.Root}/repos/{name}", temporary], cancellation);
                Remove(partial);
                await space.Machine.Pull(host, temporary, partial, cancellation);
                // Git needs these folders even when they are empty, which only files were copied of.
                Directory.CreateDirectory(Path.Combine(partial, "refs", "heads"));
                Directory.CreateDirectory(Path.Combine(partial, "objects", "info"));
                Remove(target);
                Directory.Move(partial, target);
            }
            finally
            {
                Remove(partial);
                await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-rf", temporary] }, CancellationToken.None);
            }
        }

        foreach (string gone in Directory.EnumerateDirectories(repositories).Where(folder => !names.Contains(Path.GetFileName(folder))))
        {
            Remove(gone);
        }

        string[] hashes = (await space.Machine.Shell("ls -1 \"$1\" 2>/dev/null; true", [space.Large], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        foreach (string hash in hashes.Where(hash => hash.Length == 64 && !File.Exists(Path.Combine(store, hash))))
        {
            string partial = Path.Combine(store, $".{hash}.partial");

            await using (FileStream content = File.Create(partial))
            {
                await space.Machine.Must(new MachineCommand { Arguments = ["cat", $"{space.Large}/{hash}"], Output = content }, cancellation);
            }

            File.Move(partial, Path.Combine(store, hash), true);
        }

        await File.WriteAllTextAsync(Path.Combine(destination, "README.md"), readme + "\n", cancellation);
    }

    /// <inheritdoc />
    public async Task Restore(SuiteSpace space, string source, CancellationToken cancellation = default)
    {
        string repositories = Path.Combine(source, "repos");

        if (!Directory.Exists(repositories))
        {
            throw new WorkerException($"There is no backup in {source}.");
        }

        using IDisposable held = await space.Lock(cancellation);
        await large.Prepare(space, cancellation);

        // Copies hold what came after the backup, and are made again from the restored branches.
        await space.Machine.Shell("chmod -R u+w \"$1/copies\" \"$1/shared\" 2>/dev/null; rm -rf \"$1/copies\" \"$1/gits\" \"$1/shared\"", [space.Root], cancellation);

        foreach (string folder in Directory.EnumerateDirectories(repositories, "*.git"))
        {
            string name = Path.GetFileName(folder);
            string target = space.Repository(name[..^4]);
            await space.Machine.Shell("rm -rf \"$1\"", [target], cancellation);
            await space.Machine.Push(host, folder, target, cancellation);
            await space.Machine.Shell("mkdir -p \"$1/refs/heads\" \"$1/refs/tags\" \"$1/objects/info\" \"$1/objects/pack\"", [target], cancellation);
            await git.Run(space, new GitCall { Directory = target, Arguments = ["rev-parse", "--git-dir"] }, cancellation);
        }

        string store = Path.Combine(source, "large");

        if (Directory.Exists(store))
        {
            foreach (string file in Directory.EnumerateFiles(store).Where(file => Path.GetFileName(file).Length == 64))
            {
                await using FileStream content = File.OpenRead(file);
                await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", "[ -f \"$1\" ] && exec cat > /dev/null; cat > \"$1.partial\" && chmod 444 \"$1.partial\" && mv \"$1.partial\" \"$1\"", "sh", $"{space.Large}/{Path.GetFileName(file)}"], Input = content }, cancellation);
            }
        }
    }

    private void Remove(string folder)
    {
        if (Directory.Exists(folder))
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(folder, true);
        }
    }
}
