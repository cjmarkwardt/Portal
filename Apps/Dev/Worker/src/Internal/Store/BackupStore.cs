namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Copies a suite's repositories out as ordinary bare git repositories, with their Git LFS content, and back.
/// </summary>
internal interface IBackupStore
{
    /// <summary>Copies them into a folder of this computer.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="destination">The folder.</param>
    /// <param name="previous">An earlier backup to share unchanged large files with.</param>
    /// <param name="cancellation">Cancels the backup.</param>
    /// <returns>A task that completes once they are there.</returns>
    Task BackUp(SuiteSpace space, string destination, string? previous = null, CancellationToken cancellation = default);

    /// <summary>Restores them from such a folder.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="source">The folder.</param>
    /// <param name="cancellation">Cancels the restore.</param>
    /// <returns>A task that completes once they are back.</returns>
    Task Restore(SuiteSpace space, string source, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="lfs">Git LFS.</param>
/// <param name="host">This computer.</param>
internal sealed class BackupStore(IGit git, ILfs lfs, IMachine host) : IBackupStore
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

    /// <inheritdoc />
    public async Task BackUp(SuiteSpace space, string destination, string? previous = null, CancellationToken cancellation = default)
    {
        string repositories = Path.Combine(destination, "repos");
        Directory.CreateDirectory(repositories);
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
                // After the references, so that everything they point to is there.
                await CopyContent(space, $"{space.Root}/repos/{name}", partial, previous is null ? null : Path.Combine(previous, "repos", name), cancellation);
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
        await lfs.Prepare(space, cancellation);

        // Copies hold what came after the backup, and are made again from the restored branches.
        await space.Machine.Shell("chmod -R u+w \"$1/copies\" \"$1/shared\" \"$1/prepared\" 2>/dev/null; rm -rf \"$1/copies\" \"$1/gits\" \"$1/shared\" \"$1/prepared\"", [space.Root], cancellation);

        foreach (string folder in Directory.EnumerateDirectories(repositories, "*.git"))
        {
            string name = Path.GetFileName(folder);
            string target = space.Repository(name[..^4]);
            await space.Machine.Shell("rm -rf \"$1\"", [target], cancellation);
            await space.Machine.Push(host, folder, target, "./lfs", cancellation);
            await space.Machine.Shell("mkdir -p \"$1/refs/heads\" \"$1/refs/tags\" \"$1/objects/info\" \"$1/objects/pack\"", [target], cancellation);
            await git.Run(space, new GitCall { Directory = target, Arguments = ["rev-parse", "--git-dir"] }, cancellation);
            await RestoreContent(space, folder, target, cancellation);
        }
    }

    // Large content is copied a file at a time, so that none of it is gathered in an archive on the way.
    private async Task CopyContent(SuiteSpace space, string repository, string backup, string? previous, CancellationToken cancellation)
    {
        string[] objects = (await space.Machine.Shell("find \"$1/lfs/objects\" -type f 2>/dev/null; true", [repository], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        foreach (string source in objects)
        {
            string id = source[(source.LastIndexOf('/') + 1)..];

            if (id.Length != 64)
            {
                continue;
            }

            string folder = Path.Combine(backup, "lfs", "objects", id[..2], id[2..4]);
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, id);

            // An object's name says what it holds, so one of an earlier backup is the same file. A drive without links has it copied.
            if (previous is not null && Path.Combine(previous, "lfs", "objects", id[..2], id[2..4], id) is string earlier && File.Exists(earlier)
                && (await host.Run(new MachineCommand { Arguments = ["ln", earlier, target] }, cancellation)).IsSuccess)
            {
                continue;
            }

            await using FileStream content = File.Create(target);
            await space.Machine.Must(new MachineCommand { Arguments = ["cat", source], Output = content }, cancellation);
        }
    }

    private async Task RestoreContent(SuiteSpace space, string backup, string repository, CancellationToken cancellation)
    {
        string store = Path.Combine(backup, "lfs", "objects");

        if (!Directory.Exists(store))
        {
            return;
        }

        foreach (string file in Directory.EnumerateFiles(store, "*", SearchOption.AllDirectories).Where(file => Path.GetFileName(file).Length == 64))
        {
            string id = Path.GetFileName(file);
            await using FileStream content = File.OpenRead(file);
            await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", "mkdir -p \"$(dirname \"$1\")\" && cat > \"$1\"", "sh", $"{repository}/lfs/objects/{id[..2]}/{id[2..4]}/{id}"], Input = content }, cancellation);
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
