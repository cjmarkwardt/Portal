namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Puts the files a job needs in place, and takes the files it made.
/// </summary>
internal interface IJobFiles
{
    /// <summary>Makes what a job only reads available on the suite's machine.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="sources">What it uses.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Where each is, to dispose when nothing reads them any more.</returns>
    Task<IUsedFolders> Uses(SuiteSpace space, string jobId, IReadOnlyList<ProductSource> sources, CancellationToken cancellation = default);

    /// <summary>Puts attached files where the AI can read them and says so in the prompt.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="attachments">The files.</param>
    /// <param name="prompt">The prompt.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The prompt naming them.</returns>
    Task<string> Attach(SuiteSpace space, ChangeCopy copy, IReadOnlyList<JobAttachment> attachments, string prompt, CancellationToken cancellation = default);

    /// <summary>Puts everything said and done on a change beside its attached files.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The change's copy.</param>
    /// <param name="record">What was said and done.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>What to tell the AI of it.</returns>
    Task<string> History(SuiteSpace space, ChangeCopy copy, string record, CancellationToken cancellation = default);

    /// <summary>Adds to the instructions what the AI must know about where it works.</summary>
    /// <param name="instructions">The instructions of the module.</param>
    /// <param name="product">The product edited.</param>
    /// <param name="uses">What it only reads.</param>
    /// <param name="environment">Where it works.</param>
    /// <returns>The instructions.</returns>
    string Instructions(string instructions, string product, IReadOnlyList<UsedFolder> uses, IWorkEnvironment environment);

    /// <summary>Copies the files of a run into a folder that is thrown away, and runs its script there.</summary>
    /// <param name="run">The run; its folder and output are filled here.</param>
    /// <param name="job">What was asked for, with where the files come from.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>How it ended, and the files handed back when it ended well.</returns>
    Task<(CommandResult Result, IReadOnlyList<WorkerFile> Files)> Run(ActionRun run, RunScript job, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="copies">Gives copies of states.</param>
/// <param name="repositories">The repositories.</param>
/// <param name="sandbox">Runs scripts.</param>
/// <param name="folders">Copies and removes folders.</param>
/// <param name="host">This computer.</param>
internal sealed class JobFiles(ICopyStore copies, IRepositoryStore repositories, ISandbox sandbox, IFolders folders, IMachine host) : IJobFiles
{
    /// <inheritdoc />
    public async Task<IUsedFolders> Uses(SuiteSpace space, string jobId, IReadOnlyList<ProductSource> sources, CancellationToken cancellation = default)
    {
        List<(string, IHeldFolder)> folders = [];

        try
        {
            foreach (ProductSource source in sources)
            {
                folders.Add((source.Name.AsName(), await Read(space, source, cancellation)));
            }

            return new UsedFolders(folders);
        }
        catch
        {
            new UsedFolders(folders).Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<string> Attach(SuiteSpace space, ChangeCopy copy, IReadOnlyList<JobAttachment> attachments, string prompt, CancellationToken cancellation = default)
    {
        List<string> names = [];

        foreach (JobAttachment attachment in attachments)
        {
            string name = Path.GetFileName(attachment.Name) is { Length: > 0 } given && given is not ("." or "..") ? given : "file";
            string unique = $"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(attachment.Path)))[..6]}-{name}";

            if (!File.Exists(attachment.Path))
            {
                continue;
            }

            await using FileStream content = File.OpenRead(attachment.Path);
            await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", "[ -L \"$1\" ] && rm -f \"$1\"; mkdir -p \"$1\" && rm -f \"$1/$2\" && cat > \"$1/$2\"", "sh", $"{copy.Root}/.attachments", unique], Input = content }, cancellation);
            names.Add($".attachments/{unique}");
        }

        return names.Count == 0 ? prompt : $"{prompt}\n\nAttached files, which you can read:\n{string.Join('\n', names.Select(name => $"- {name}"))}";
    }

    /// <inheritdoc />
    public async Task<string> History(SuiteSpace space, ChangeCopy copy, string record, CancellationToken cancellation = default)
    {
        await using MemoryStream content = new(Encoding.UTF8.GetBytes(record));
        await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", "[ -L \"$1\" ] && rm -f \"$1\"; mkdir -p \"$1\" && rm -f \"$1/history.md\" && cat > \"$1/history.md\"", "sh", $"{copy.Root}/.attachments"], Input = content }, cancellation);
        return "Everything said and done on this change so far is in `.attachments/history.md`, for when you need more than you were told.";
    }

    /// <inheritdoc />
    public string Instructions(string instructions, string product, IReadOnlyList<UsedFolder> uses, IWorkEnvironment environment)
    {
        StringBuilder text = new(instructions.Trim());
        text.Append("\n\n## Where you work\n");
        text.Append($"The folder you start in holds `{product}/`, the product you change. Change files only inside it.\n");

        if (uses.Count > 0)
        {
            text.Append($"It also holds {string.Join(", ", uses.Select(used => $"`{used.Name}/`"))}, which the product uses and which are only there to read.\n");
        }

        text.Append($"Shell commands run in a Linux environment of this change, in which that folder is `{environment.Inside}`.\n");
        text.Append("Never use git: history is managed for you.\n");
        text.Append($"Follow the instructions of `{product}/AGENTS.md` or `{product}/CLAUDE.md` when there is one.\n");

        if (environment.SetupProblem is not null)
        {
            text.Append($"The product's Setup script failed, so only the standard tools are there. It said:\n{environment.SetupProblem}\n");
        }

        return text.ToString();
    }

    /// <inheritdoc />
    public async Task<(CommandResult Result, IReadOnlyList<WorkerFile> Files)> Run(ActionRun run, RunScript job, CancellationToken cancellation = default)
    {
        SuiteSpace space = run.Space;

        try
        {
            await folders.Remove(space, [run.Folder, run.Output], cancellation);
            await space.Machine.Shell("mkdir -p \"$1\" \"$2\"", [run.Folder, run.Output], cancellation);
            List<UsedFolder> used = [];

            foreach (string name in (string[])[run.Name, .. job.Uses.Select(use => use.AsName())])
            {
                string copy = $"{run.Folder}/{name}";

                if (name == run.Name && job.Source is { } source)
                {
                    using IHeldFolder read = await Read(space, source, cancellation);
                    await folders.Clone(space, read.Folder, copy, cancellation);
                    continue;
                }

                await space.Machine.Push(host, Path.Combine(job.Folder, name), copy, cancellation);

                if (name != run.Name)
                {
                    used.Add(new UsedFolder { Name = name, Folder = copy });
                }
            }

            Action<string>? written = run.Written;
            SecretFilter filter = new(run.Secrets);
            CommandResult result = await sandbox.Run(run with { Uses = used, Written = written is null ? null : text => written(filter.Pass(text)) }, cancellation);
            written?.Invoke(filter.Rest());
            return (result, result.IsSuccess ? await Collect(space, run.Output, job.OutputFolder, cancellation) : []);
        }
        finally
        {
            await folders.Remove(space, [run.Folder, run.Output], CancellationToken.None);
        }
    }

    private async Task<IHeldFolder> Read(SuiteSpace space, ProductSource source, CancellationToken cancellation)
        => await copies.Read(space, source.ProductId, source.LineId, source.Commit ?? await repositories.Head(space, source.ProductId, source.LineId, cancellation), cancellation);

    // Each file at the top is one handed back; a folder is handed back as a zip of it.
    private async Task<IReadOnlyList<WorkerFile>> Collect(SuiteSpace space, string source, string destination, CancellationToken cancellation)
    {
        // Beside where they go, so that they are moved there rather than written twice.
        string temporary = $"{Path.TrimEndingDirectorySeparator(destination)}-arriving-{Guid.NewGuid():N}";

        try
        {
            await space.Machine.Pull(host, source, temporary, cancellation);
            Directory.CreateDirectory(destination);
            List<string> names = [];

            foreach (string file in Directory.GetFiles(temporary))
            {
                // Removed first: a file there may be shared with another release, which writing over it would change.
                string name = Path.GetFileName(file);
                File.Delete(Path.Combine(destination, name));
                File.Move(file, Path.Combine(destination, name));
                names.Add(name);
            }

            foreach (string folder in Directory.GetDirectories(temporary))
            {
                string name = $"{Path.GetFileName(folder)}.zip";
                File.Delete(Path.Combine(destination, name));
                await ZipFile.CreateFromDirectoryAsync(folder, Path.Combine(destination, name), cancellationToken: cancellation);
                names.Add(name);
            }

            List<WorkerFile> files = [];

            foreach (string name in names.Order(StringComparer.Ordinal))
            {
                await using FileStream content = File.OpenRead(Path.Combine(destination, name));
                files.Add(new WorkerFile { Name = name, Size = content.Length, Sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(content, cancellation)) });
            }

            return files;
        }
        finally
        {
            if (Directory.Exists(temporary))
            {
                Directory.Delete(temporary, true);
            }
        }
    }
}
