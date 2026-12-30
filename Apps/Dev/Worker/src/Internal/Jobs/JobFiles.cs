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
    /// <returns>Where each is.</returns>
    Task<IReadOnlyList<UsedFolder>> Uses(SuiteSpace space, string jobId, IReadOnlyList<ProductSource> sources, CancellationToken cancellation = default);

    /// <summary>Puts attached files where the AI can read them and says so in the prompt.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="attachments">The files.</param>
    /// <param name="prompt">The prompt.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The prompt naming them.</returns>
    Task<string> Attach(SuiteSpace space, ChangeCopy copy, IReadOnlyList<JobAttachment> attachments, string prompt, CancellationToken cancellation = default);

    /// <summary>Puts everything said and done on a change beside its attached files, and tells the AI of it.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The change's copy.</param>
    /// <param name="record">What was said and done.</param>
    /// <param name="prompt">The prompt.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The prompt, naming the file.</returns>
    Task<string> History(SuiteSpace space, ChangeCopy copy, string record, string prompt, CancellationToken cancellation = default);

    /// <summary>Adds to the instructions what the AI must know about where it works.</summary>
    /// <param name="instructions">The instructions of the module.</param>
    /// <param name="product">The product edited.</param>
    /// <param name="uses">What it only reads.</param>
    /// <param name="environment">Where it works.</param>
    /// <returns>The instructions.</returns>
    string Instructions(string instructions, string product, IReadOnlyList<UsedFolder> uses, IWorkEnvironment environment);

    /// <summary>Copies a state, with what it uses, into a folder that is thrown away, and runs a script there.</summary>
    /// <param name="run">The run; its folder and output are filled here.</param>
    /// <param name="commit">The state of the product.</param>
    /// <param name="uses">What it uses.</param>
    /// <param name="output">A folder of this computer for the files handed back.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>How it ended, and the files handed back when it ended well.</returns>
    Task<(CommandResult Result, IReadOnlyList<WorkerFile> Files)> Run(ActionRun run, string commit, IReadOnlyList<UsedFolder> uses, string? output, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="copies">Gives copies of states.</param>
/// <param name="repositories">The repositories.</param>
/// <param name="sandbox">Runs scripts.</param>
/// <param name="host">This computer.</param>
internal sealed class JobFiles(ICopyStore copies, IRepositoryStore repositories, ISandbox sandbox, IMachine host) : IJobFiles
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UsedFolder>> Uses(SuiteSpace space, string jobId, IReadOnlyList<ProductSource> sources, CancellationToken cancellation = default)
    {
        List<UsedFolder> folders = [];

        foreach (ProductSource source in sources)
        {
            string folder;

            if (source.ReleaseFolder is not null)
            {
                folder = $"{space.Root}/releases/{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source.ReleaseFolder)))[..16]}";
                await space.Machine.Shell("rm -rf \"$1\"; mkdir -p \"$1\"", [folder], cancellation);

                if (Directory.Exists(source.ReleaseFolder))
                {
                    await space.Machine.Push(host, source.ReleaseFolder, folder, cancellation: cancellation);
                }
            }
            else
            {
                string commit = source.Commit ?? await repositories.Head(space, source.ProductId, source.LineId, cancellation);
                using IDisposable held = await space.Lock(cancellation);
                folder = await copies.Shared(space, source.ProductId, commit, cancellation);
            }

            folders.Add(new UsedFolder { Name = source.Name.AsName(), Folder = folder });
        }

        return folders;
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
    public async Task<string> History(SuiteSpace space, ChangeCopy copy, string record, string prompt, CancellationToken cancellation = default)
    {
        await using MemoryStream content = new(Encoding.UTF8.GetBytes(record));
        await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", "[ -L \"$1\" ] && rm -f \"$1\"; mkdir -p \"$1\" && rm -f \"$1/history.md\" && cat > \"$1/history.md\"", "sh", $"{copy.Root}/.attachments"], Input = content }, cancellation);
        return $"{prompt}\n\nEverything said and done on this change so far is in `.attachments/history.md`, for when you need more than you were told.";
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
        text.Append("If you cannot finish what is asked, end your reply with a line `CANNOT: <reason>`. Otherwise do not write such a line.\n");

        if (environment.SetupProblem is not null)
        {
            text.Append($"The product's Setup script failed, so only the standard tools are there. It said:\n{environment.SetupProblem}\n");
        }

        return text.ToString();
    }

    /// <inheritdoc />
    public async Task<(CommandResult Result, IReadOnlyList<WorkerFile> Files)> Run(ActionRun run, string commit, IReadOnlyList<UsedFolder> uses, string? output, CancellationToken cancellation = default)
    {
        SuiteSpace space = run.Space;

        try
        {
            string shared;

            using (await space.Lock(cancellation))
            {
                shared = await copies.Shared(space, run.ProductId, commit, cancellation);
            }

            await space.Machine.Shell("rm -rf \"$2\" \"$4\"; mkdir -p \"$2\" \"$4\" && cp -a --reflink=auto \"$1\" \"$2/$3\"", [shared, run.Folder, run.Name, run.Output], cancellation);

            foreach (UsedFolder used in uses)
            {
                await space.Machine.Shell("cp -a --reflink=auto \"$1\" \"$2\"", [used.Folder, $"{run.Folder}/{used.Name}"], cancellation);
            }

            Action<string>? written = run.Written;
            SecretFilter filter = new(run.Secrets);
            CommandResult result = await sandbox.Run(run with { Uses = uses, Written = written is null ? null : text => written(filter.Pass(text)) }, cancellation);
            written?.Invoke(filter.Rest());
            return (result, result.IsSuccess && output is not null ? await Collect(space, run.Output, output, cancellation) : []);
        }
        finally
        {
            await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-rf", run.Folder, run.Output] }, CancellationToken.None);
        }
    }

    // Each file at the top is one handed back; a folder is handed back as a zip of it.
    private async Task<IReadOnlyList<WorkerFile>> Collect(SuiteSpace space, string source, string destination, CancellationToken cancellation)
    {
        string temporary = Directory.CreateTempSubdirectory("dev-output-").FullName;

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
                File.Copy(file, Path.Combine(destination, name));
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
            Directory.Delete(temporary, true);
        }
    }
}
