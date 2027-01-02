namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Makes products' repositories from git repositories elsewhere.
/// </summary>
internal interface IImporter
{
    /// <summary>Makes a product's repository holding the files of one elsewhere.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">What to import.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>What was left out.</returns>
    /// <exception cref="WorkerException">It could not be imported, or was cancelled.</exception>
    Task<ImportResult> Import(SuiteSpace space, ImportRepository request, CancellationToken cancellation = default);

    /// <summary>Stops the import of a product.</summary>
    /// <param name="productId">The product.</param>
    /// <returns>A task that completes once it has stopped.</returns>
    Task Cancel(string productId);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="lfs">Git LFS.</param>
/// <param name="repositories">The repositories.</param>
/// <param name="options">How the worker was started.</param>
/// <param name="proxies">Keeps git to the internet.</param>
/// <param name="downloader">Keeps large files to it.</param>
internal sealed class Importer(IGit git, ILfs lfs, IRepositoryStore repositories, WorkerOptions options, IGuardedProxy.IFactory proxies, ILfsDownloader downloader) : IImporter
{
    private readonly ConcurrentDictionary<string, (CancellationTokenSource Source, Task Ended)> running = new();

    private readonly ConcurrentDictionary<string, bool> cancelled = new();

    // Leaves of the files fetched, also by an earlier try, exactly those named on input, and fails when one is missing.
    private readonly string settle = """
        set -e
        export LC_ALL=C
        sort -u > "$2/named"
        mkdir -p "$1"
        cd "$1"
        find . -type f -printf '%f %P\n' > "$2/listed"
        sort "$2/listed" > "$2/had"
        cut -d' ' -f1 "$2/had" > "$2/present"
        comm -13 "$2/present" "$2/named" > "$2/missing"
        [ ! -s "$2/missing" ] || exit 1
        join -v 1 "$2/had" "$2/named" > "$2/others"
        cut -d' ' -f2- "$2/others" > "$2/paths"
        xargs -r -d '\n' rm -f -- < "$2/paths"
        """;

    /// <inheritdoc />
    public async Task<ImportResult> Import(SuiteSpace space, ImportRepository request, CancellationToken cancellation = default)
    {
        string productId = request.ProductId.AsId();
        Uri address = Check(request);
        CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

        if (!running.TryAdd(productId, (source, ended.Task)))
        {
            source.Dispose();
            throw new WorkerException("The product is being imported already.");
        }

        try
        {
            if (cancelled.ContainsKey(productId))
            {
                await source.CancelAsync();
            }

            return await Fetch(space, request, address, source.Token);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new WorkerException("The import was cancelled.");
        }
        finally
        {
            running.TryRemove(productId, out _);
            source.Dispose();
            ended.SetResult();
        }
    }

    /// <inheritdoc />
    public async Task Cancel(string productId)
    {
        cancelled[productId.AsId()] = true;

        if (running.TryGetValue(productId, out (CancellationTokenSource Source, Task Ended) import))
        {
            try
            {
                await import.Source.CancelAsync();
            }
            catch (ObjectDisposedException)
            {
            }

            await import.Ended;
        }
    }

    private async Task<ImportResult> Fetch(SuiteSpace space, ImportRepository request, Uri address, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        string temporary = $"{space.Root}/imports/{request.ProductId}";
        string clone = $"{temporary}/source";
        string made = $"{temporary}/product.git";

        // Apart from the rest, as it is kept for another try when this one fails.
        string fetched = request.FetchedId is { } kept ? $"{space.Root}/fetched/{kept.AsId()}" : $"{temporary}/fetched";
        await space.Machine.Shell("rm -rf \"$1\" && mkdir -p \"$1\" \"$2\" && chmod 700 \"$1\" \"$2\" && touch \"$2\"", [temporary, fetched], cancellation);

        // On the server nothing else keeps an address someone typed from leading to it or its local network. A runner's
        // worker imports in its virtual machine, whose network does.
        await using IGuardedProxy? proxy = options.IsDirect || options.IsRunner ? null : proxies.Create();

        try
        {
            await Write(space, $"{temporary}/config", Settings(address, proxy?.Address), cancellation);

            if (request.Token.Length > 0)
            {
                // Most servers take any name beside a token.
                string name = request.UserName.Length > 0 ? request.UserName : "oauth2";
                await Write(space, $"{temporary}/credential", $"username={name}\npassword={request.Token}\n", cancellation);
            }

            Dictionary<string, string> environment = new()
            {
                ["GIT_CONFIG_GLOBAL"] = $"{temporary}/config",
                ["GIT_CONFIG_NOSYSTEM"] = "1",
                ["GIT_ATTR_NOSYSTEM"] = "1",
                ["GIT_TERMINAL_PROMPT"] = "0",
                ["GIT_ASKPASS"] = "false",
                ["DEV_CREDENTIAL"] = $"{temporary}/credential",
                // Anything else, such as a path, could reach the other suites on the same machine.
                ["GIT_ALLOW_PROTOCOL"] = options.IsDirect ? "https:file" : "https",
                ["GIT_LFS_SKIP_SMUDGE"] = "1",
                ["LC_ALL"] = "C.UTF-8"
            };

            if (proxy is not null)
            {
                environment["no_proxy"] = "";
                environment["NO_PROXY"] = "";
            }

            Task<CommandResult> Run(params string[] arguments)
                => space.Machine.Run(new MachineCommand { Arguments = arguments, Folder = temporary, Environment = environment, IsStoppable = true }, cancellation);

            async Task<string> Must(params string[] arguments)
            {
                CommandResult result = await Run(arguments);
                return result.IsSuccess ? result.Output : throw new WorkerException(Explain(result, request));
            }

            string[] branch = request.Branch.Length == 0 ? [] : [$"--branch={request.Branch}"];
            await Must(["git", "clone", "--quiet", "--no-checkout", "--depth=1", "--single-branch", "--no-tags", .. branch, "--", request.Url, clone]);

            if (!(await Run("git", "-C", clone, "rev-parse", "--verify", "--quiet", "HEAD^{commit}")).IsSuccess)
            {
                throw new WorkerException("The repository is empty.");
            }

            IReadOnlyDictionary<string, LfsObject> stored = await lfs.List(space, $"{clone}/.git", "HEAD", cancellation);

            if (stored.Count > 0)
            {
                string endpoint = await Endpoint(clone, Run);

                if (proxy is null)
                {
                    await Must("git", "-C", clone, "config", "lfs.storage", fetched);
                    await Run("git", "-C", clone, "lfs", "fetch", "--include=*", "--exclude=", "origin", "HEAD");
                }
                else
                {
                    LfsDownload download = new()
                    {
                        Repository = address,
                        Endpoint = new Uri(endpoint),
                        Objects = [.. stored.Values],
                        Folder = $"{fetched}/objects",
                        UserName = request.UserName.Length > 0 ? request.UserName : "oauth2",
                        Token = request.Token
                    };
                    await downloader.Download(download, cancellation);
                }

                await Settle(space, temporary, fetched, stored, cancellation);
            }

            string[] submodules = [.. (await Must("sh", "-c", "git -C \"$1\" ls-tree -r -z HEAD > \"$2\" && { LC_ALL=C grep -z '^160000 ' \"$2\" || [ $? = 1 ]; }", "sh", clone, $"{temporary}/entries"))
                .Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(entry => entry[(entry.IndexOf('\t', StringComparison.Ordinal) + 1)..])];
            await Must("git", "-C", clone, "read-tree", "HEAD");
            await Must(["git", "-C", clone, "update-index", "--force-remove", "--", ".gitmodules", ".lfsconfig", .. submodules]);
            string tree = (await Must("git", "-C", clone, "write-tree")).Trim();
            string start = await repositories.Initialize(space, made, request.LineId, cancellation);

            // Only the files are taken over, straight from the one repository into the other: the commit they came with
            // stays behind, and with it all that names it. What is cut short on the way is refused as no whole pack.
            await Must("sh", "-c", "printf '%s\\n' \"$2\" | git --git-dir=\"$1\" pack-objects --revs --stdout --delta-base-offset -q | git --git-dir=\"$3\" index-pack --stdin > /dev/null", "sh", $"{clone}/.git", tree, made);
            string commit = (await git.Run(space, new GitCall { Directory = made, Arguments = ["commit-tree", tree, "-p", start, "-m", "Import"] }, cancellation)).Trim();
            await git.Run(space, new GitCall { Directory = made, Arguments = ["update-ref", $"refs/heads/lines/{request.LineId.AsId()}", commit] }, cancellation);

            using (await space.Lock(cancellation))
            {
                // In one step, so that a repository is only ever there whole.
                await space.Machine.Shell("[ ! -e \"$2\" ] && { [ -z \"$4\" ] || { mkdir -p \"$1/lfs\" && mv \"$3/objects\" \"$1/lfs/objects\"; }; } && mv \"$1\" \"$2\" && { rm -rf \"$3\" || true; }", [made, space.Repository(request.ProductId), fetched, stored.Count > 0 ? "stored" : ""], cancellation);
            }

            return new ImportResult { Submodules = submodules };
        }
        finally
        {
            await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-rf", temporary] }, CancellationToken.None);
        }
    }

    private async Task<string> Endpoint(string clone, Func<string[], Task<CommandResult>> run)
    {
        CommandResult described = await run(["git", "-C", clone, "lfs", "env"]);
        string? endpoint = described.Output.Split('\n').FirstOrDefault(line => line.StartsWith("Endpoint=", StringComparison.Ordinal))?["Endpoint=".Length..].Split(' ')[0];

        // The repository says where its large files are, which must be somewhere reached like the repository itself.
        if (endpoint is null || !(endpoint.StartsWith("https://", StringComparison.Ordinal) || (options.IsDirect && endpoint.StartsWith("file://", StringComparison.Ordinal))))
        {
            throw new WorkerException("The repository keeps its Git LFS files somewhere that is not reached over https.");
        }

        return endpoint;
    }

    private async Task Settle(SuiteSpace space, string temporary, string fetched, IReadOnlyDictionary<string, LfsObject> stored, CancellationToken cancellation)
    {
        using MemoryStream named = new(Encoding.ASCII.GetBytes(string.Concat(stored.Values.Select(item => item.Id + "\n"))));

        if (!(await space.Machine.Run(new MachineCommand { Arguments = ["sh", "-c", settle, "sh", $"{fetched}/objects", temporary], Input = named }, cancellation)).IsSuccess)
        {
            throw new WorkerException("Not all of the repository's Git LFS files could be downloaded.");
        }
    }

    private Uri Check(ImportRepository request)
    {
        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out Uri? address) || !(address.Scheme == Uri.UriSchemeHttps || (options.IsDirect && address.IsFile)) || address.UserInfo.Length > 0)
        {
            throw new WorkerException("The address of a repository starts with https:// and holds no user name or token.");
        }

        if (request.Branch.StartsWith('-') || request.Branch.Any(item => char.IsWhiteSpace(item) || char.IsControl(item)))
        {
            throw new WorkerException("That is not a branch name.");
        }

        if (request.UserName.Contains(':') || request.UserName.Any(char.IsControl) || request.Token.Any(char.IsControl))
        {
            throw new WorkerException("That is not a user name and token.");
        }

        return address;
    }

    private string Settings(Uri address, Uri? proxy)
        // The token is only given to this server, so that wherever else the repository points never gets it.
        => (proxy is null ? "" : $"[http]\n\tproxy = {proxy.GetLeftPart(UriPartial.Authority)}\n")
            + "[core]\n\thooksPath = /dev/null\n\tfsmonitor = false\n[credential]\n\thelper =\n"
            + $"[credential \"{address.GetLeftPart(UriPartial.Authority)}\"]\n\thelper = \"!test ! -f \\\"$DEV_CREDENTIAL\\\" || cat \\\"$DEV_CREDENTIAL\\\" #\"\n";

    // Files only Dev reads, so that a token is never in the process list or the clone.
    private async Task Write(SuiteSpace space, string file, string content, CancellationToken cancellation)
    {
        using MemoryStream input = new(Encoding.UTF8.GetBytes(content));
        await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", "umask 077 && cat > \"$1\"", "sh", file], Input = input }, cancellation);
    }

    // What git said, without the address or token, as this is kept and sent in a notification.
    private string Explain(CommandResult result, ImportRepository request)
    {
        string said = result.Tail;
        bool Says(string part)
            => said.Contains(part, StringComparison.OrdinalIgnoreCase);

        // What the proxy of an import on the server answered.
        if (Says("403 from proxy") || Says("CONNECT tunnel failed, response 403"))
        {
            return "The server in the address could not be reached. One on a local network cannot be.";
        }

        if (Says("502 from proxy") || Says("CONNECT tunnel failed, response 502"))
        {
            return "The server in the address was not found, or could not be reached.";
        }

        if (Says("Authentication failed") || Says("could not read Username") || Says("could not read Password") || Says("error: 401") || Says("error: 403"))
        {
            return "The repository needs a user name and access token, or those given were refused.";
        }

        if (Says("Remote branch"))
        {
            return $"The repository has no branch {request.Branch}.";
        }

        if (Says("not found") && Says("repository"))
        {
            return "There is no repository at that address, or the token may not read it.";
        }

        if (Says("Could not resolve host"))
        {
            return "The server in the address was not found.";
        }

        if (Says("Failed to connect") || Says("Couldn't connect"))
        {
            return "The server in the address could not be reached. One on a local network cannot be.";
        }

        string[] lines = said.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string problem = lines.LastOrDefault(line => line.StartsWith("fatal:", StringComparison.Ordinal) || line.StartsWith("error:", StringComparison.Ordinal)) ?? lines.LastOrDefault() ?? "";
        problem = Regex.Replace(problem, @"'?\b(https?|file)://[^\s'""]*'?", "the repository");

        if (request.Token.Length > 0)
        {
            problem = problem.Replace(request.Token, "***", StringComparison.Ordinal);
        }

        return $"The repository could not be fetched: {(problem.Length > 300 ? problem[..300] : problem)}";
    }
}
