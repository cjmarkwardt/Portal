namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Answers clones and fetches of a product's repository. Each is given a repository of its own, made for it and
/// removed after, which holds the refs of its <see cref="GitView" /> alone and borrows the objects of the product's,
/// so that no other ref is named and nothing is written to the product's repository. Git speaks its first protocol,
/// which hands out only what those refs reach; the second would hand out any object asked for by its identifier.
/// </summary>
internal interface IGitServer
{
    /// <summary>Removes what a worker stopped in the middle left behind.</summary>
    void Clear();

    /// <summary>Gets whether a product's repository is there to be served.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <returns>Whether it is.</returns>
    bool Exists(SuiteSpace space, string productId);

    /// <summary>Writes the refs as git advertises them.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="view">What is served.</param>
    /// <param name="output">Where they are written.</param>
    /// <param name="cancellation">Stops git.</param>
    /// <returns>A task that completes once they are written.</returns>
    /// <exception cref="WorkerException">Git failed.</exception>
    Task Advertise(SuiteSpace space, GitView view, Stream output, CancellationToken cancellation = default);

    /// <summary>Answers a fetch.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="view">What is served.</param>
    /// <param name="request">What git sent, which is read to its end before anything is answered.</param>
    /// <param name="output">Where the answer is written.</param>
    /// <param name="cancellation">Stops git.</param>
    /// <returns>A task that completes once it is answered.</returns>
    /// <exception cref="WorkerException">The request is too large or git failed without saying anything.</exception>
    Task Upload(SuiteSpace space, GitView view, Stream request, Stream output, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="options">Says where the worker keeps its own data.</param>
/// <param name="git">Runs git.</param>
internal sealed class GitServer(WorkerOptions options, IGit git) : IGitServer
{
    // What is wanted and had, one short line each: far more than any repository here has of either.
    private readonly long requestLimit = 64L * 1024 * 1024;

    private readonly TimeSpan longest = TimeSpan.FromHours(1);

    private readonly Regex refName = new(@"^refs/(heads|tags)/[A-Za-z0-9][A-Za-z0-9._-]*(/[A-Za-z0-9][A-Za-z0-9._-]*)?\z");

    private readonly Regex objectId = new(@"^[0-9a-f]{40,64}\z");

    private string Folder => Path.Combine(Path.GetFullPath(options.Data), "served");

    /// <inheritdoc />
    public void Clear()
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, true);
        }
    }

    /// <inheritdoc />
    public bool Exists(SuiteSpace space, string productId)
        => Directory.Exists(Path.Combine(space.Repository(productId), "objects"));

    /// <inheritdoc />
    public async Task Advertise(SuiteSpace space, GitView view, Stream output, CancellationToken cancellation = default)
    {
        string served = await Make(space, view, cancellation);

        try
        {
            await Serve(space, served, ["--advertise-refs"], null, output, cancellation);
        }
        finally
        {
            Directory.Delete(served, true);
        }
    }

    /// <inheritdoc />
    public async Task Upload(SuiteSpace space, GitView view, Stream request, Stream output, CancellationToken cancellation = default)
    {
        string served = await Make(space, view, cancellation);

        try
        {
            // Through a file, so that git can answer while it reads without either side holding the other up.
            await using FileStream input = new(Path.Combine(served, "request"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous);

            if (view.IsCompressed)
            {
                await using GZipStream plain = new(request, CompressionMode.Decompress, true);
                await Keep(plain, input, cancellation);
            }
            else
            {
                await Keep(request, input, cancellation);
            }

            input.Position = 0;
            await Serve(space, served, [], input, output, cancellation);
        }
        finally
        {
            Directory.Delete(served, true);
        }
    }

    private async Task Keep(Stream from, Stream to, CancellationToken cancellation)
    {
        byte[] buffer = new byte[81920];
        long total = 0;

        try
        {
            while (await from.ReadAsync(buffer, cancellation) is > 0 and int count)
            {
                total += count;

                if (total > requestLimit)
                {
                    throw new WorkerException("The request is too large.");
                }

                await to.WriteAsync(buffer.AsMemory(0, count), cancellation);
            }
        }
        catch (InvalidDataException)
        {
            throw new WorkerException("The request is not compressed as it says.");
        }
    }

    private async Task<string> Make(SuiteSpace space, GitView view, CancellationToken cancellation)
    {
        string productId = view.ProductId.AsId();
        string repository = Path.GetFullPath(space.Repository(productId));

        if (!Exists(space, productId))
        {
            throw new WorkerException("There is no repository.");
        }

        List<(string Name, string Commit)> refs = await Resolve(space, repository, view.Refs, cancellation);
        string served = Path.Combine(Folder, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(served, "refs"));
        Directory.CreateDirectory(Path.Combine(served, "objects", "info"));

        try
        {
            string head = $"refs/heads/{view.Head}";
            await File.WriteAllTextAsync(Path.Combine(served, "HEAD"), $"ref: {(refName.IsMatch(head) ? head : "refs/heads/main")}\n", cancellation);
            await File.WriteAllTextAsync(Path.Combine(served, "config"), "[core]\n\trepositoryformatversion = 0\n\tbare = true\n", cancellation);
            await File.WriteAllTextAsync(Path.Combine(served, "objects", "info", "alternates"), Path.Combine(repository, "objects") + "\n", cancellation);
            string shallow = Path.Combine(repository, "shallow");

            if (File.Exists(shallow))
            {
                File.Copy(shallow, Path.Combine(served, "shallow"));
            }

            await File.WriteAllTextAsync(Path.Combine(served, "packed-refs"), "# pack-refs with: peeled fully-peeled sorted \n" + string.Concat(refs.OrderBy(item => item.Name, StringComparer.Ordinal).Select(item => $"{item.Commit} {item.Name}\n")), cancellation);
            return served;
        }
        catch
        {
            Directory.Delete(served, true);
            throw;
        }
    }

    private async Task<List<(string Name, string Commit)>> Resolve(SuiteSpace space, string repository, IReadOnlyList<GitRef> wanted, CancellationToken cancellation)
    {
        Dictionary<string, string> branches = (await git.Run(space, new GitCall { Directory = repository, Arguments = ["for-each-ref", "--format=%(refname) %(objectname)", "refs/heads/lines/", "refs/heads/changes/"] }, cancellation))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => entry.Split(' '))
            .ToDictionary(parts => parts[0], parts => parts[1]);
        string[] named = [.. wanted.Select(item => item.Commit).OfType<string>().Where(commit => objectId.IsMatch(commit)).Distinct()];
        HashSet<string> present = [];

        if (named.Length > 0)
        {
            string checkedCommits = await git.Run(space, new GitCall { Directory = repository, Arguments = ["cat-file", "--batch-check=%(objectname) %(objecttype)"], Input = string.Concat(named.Select(commit => commit + "\n")) }, cancellation);
            present = [.. checkedCommits.Split('\n').Where(line => line.EndsWith(" commit", StringComparison.Ordinal)).Select(line => line.Split(' ')[0])];
        }

        Dictionary<string, string> refs = new(StringComparer.Ordinal);

        foreach (GitRef item in wanted)
        {
            string? commit = item.LineId is { } line ? branches.GetValueOrDefault($"refs/heads/lines/{line.AsId()}")
                : item.ChangeId is { } change ? branches.GetValueOrDefault($"refs/heads/changes/{change.AsId()}")
                : item.Commit is { } given && present.Contains(given) ? given
                : null;

            // A name git would not take would keep every other from being served.
            if (commit is not null && refName.IsMatch(item.Name) && !item.Name.Contains("..", StringComparison.Ordinal) && !item.Name.EndsWith(".lock", StringComparison.Ordinal) && !item.Name.EndsWith('.'))
            {
                refs.TryAdd(item.Name, commit);
            }
        }

        return [.. refs.Select(item => (item.Key, item.Value))];
    }

    private async Task Serve(SuiteSpace space, string served, IReadOnlyList<string> arguments, Stream? input, Stream output, CancellationToken cancellation)
    {
        // Nothing of the client reaches git's arguments or environment, and no settings but those written above.
        ProcessStartInfo start = space.Machine.Start(new MachineCommand
        {
            Arguments = ["git", "-c", "core.hooksPath=/dev/null", "upload-pack", "--strict", "--stateless-rpc", "--timeout=600", .. arguments, served],
            Folder = served,
            Environment = new Dictionary<string, string>
            {
                ["GIT_CONFIG_GLOBAL"] = "/dev/null",
                ["GIT_CONFIG_NOSYSTEM"] = "1",
                ["GIT_PROTOCOL"] = "version=0",
                ["LC_ALL"] = "C.UTF-8"
            }
        });
        start.UseShellExecute = false;
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(longest);
        using Process process = Process.Start(start) ?? throw new WorkerException("git did not start.");
        long written = 0;

        try
        {
            Task<string> errors = process.StandardError.ReadToEndAsync(limit.Token);
            Task feeding = Feed(process, input, limit.Token);
            byte[] buffer = new byte[81920];

            // Copied to the end however slowly the client takes it, which holds git up rather than memory.
            while (await process.StandardOutput.BaseStream.ReadAsync(buffer, limit.Token) is > 0 and int count)
            {
                await output.WriteAsync(buffer.AsMemory(0, count), limit.Token);
                written += count;
            }

            await feeding;
            string said = await errors;
            await process.WaitForExitAsync(limit.Token);

            // What git has to say of a request it refuses is in its answer, which the client reads.
            if (process.ExitCode != 0 && written == 0)
            {
                throw new WorkerException($"git upload-pack failed: {said.Trim()}");
            }
        }
        finally
        {
            // Git waits for a reader that has gone, so it is ended with whatever it started.
            End(process);
        }
    }

    private async Task Feed(Process process, Stream? input, CancellationToken cancellation)
    {
        try
        {
            if (input is not null)
            {
                await input.CopyToAsync(process.StandardInput.BaseStream, cancellation);
            }

            process.StandardInput.Close();
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
        {
        }
    }

    private void End(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(true);
                process.WaitForExit(TimeSpan.FromSeconds(5));
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
        }
    }
}
