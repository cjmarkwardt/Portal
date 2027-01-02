namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// What a runner's repositories get from Dev and give back. A state comes as one commit without those before it, and
/// goes back as one commit on top, so only what differs is ever sent.
/// </summary>
internal interface IStateStore
{
    /// <summary>Says what there is of a state.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The state.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>What there is.</returns>
    Task<StateFound> Find(SuiteSpace space, FindState request, CancellationToken cancellation = default);

    /// <summary>Takes a state in.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The state.</param>
    /// <param name="pack">Its objects that were not there.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is there.</returns>
    /// <exception cref="WorkerException">It cannot be read.</exception>
    Task Take(SuiteSpace space, TakeState request, Stream pack, CancellationToken cancellation = default);

    /// <summary>Takes a content in, or more of one.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The content.</param>
    /// <param name="bytes">Its bytes from where it was had to.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once the bytes are kept, and the content is checked when it is whole.</returns>
    /// <exception cref="WorkerException">It is not the content it says it is.</exception>
    Task Take(SuiteSpace space, TakeLfs request, Stream bytes, CancellationToken cancellation = default);

    /// <summary>Keeps the work in a change's copy as a commit to be sent.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>What is to be sent.</returns>
    /// <exception cref="WorkerException">The change has no copy.</exception>
    Task<PushMade> Make(SuiteSpace space, MakePush request, CancellationToken cancellation = default);

    /// <summary>Gets what was to be sent and never arrived.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>What is to be sent, or nothing.</returns>
    Task<PushMade> Left(SuiteSpace space, FindPush request, CancellationToken cancellation = default);

    /// <summary>Forgets what was to be sent.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The change, and what Dev has now.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is gone.</returns>
    Task End(SuiteSpace space, EndPush request, CancellationToken cancellation = default);

    /// <summary>Reads a part of what is to be sent.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The part.</param>
    /// <param name="output">Where it goes.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is written.</returns>
    /// <exception cref="WorkerException">It is not there.</exception>
    Task Read(SuiteSpace space, ReadPart request, Stream output, CancellationToken cancellation = default);

    /// <summary>Sets what a line has.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The line.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is set.</returns>
    Task Keep(SuiteSpace space, KeepLine request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="names">Says which files are kept by pointer.</param>
/// <param name="lfs">Git LFS.</param>
/// <param name="copies">The copies of changes.</param>
/// <param name="repositories">The repositories.</param>
internal sealed class StateStore(IGit git, ILfsNames names, ILfs lfs, ICopyStore copies, IRepositoryStore repositories) : IStateStore
{
    // Enough for git to find what is alike, however many states there are.
    private readonly int known = 64;

    private readonly ConcurrentDictionary<string, SemaphoreSlim> making = new();

    /// <inheritdoc />
    public async Task<StateFound> Find(SuiteSpace space, FindState request, CancellationToken cancellation = default)
    {
        string productId = request.ProductId.AsId();
        string commit = request.Commit.AsId();
        string repository = space.Repository(productId);

        // Work that starts at once on a product not had yet asks for it at once.
        SemaphoreSlim one = making.GetOrAdd(repository, _ => new(1, 1));
        await one.WaitAsync(cancellation);
        try
        {
            await space.Machine.Shell("[ -f \"$1/HEAD\" ] || git init --bare --quiet --initial-branch=main \"$1\" || exit 1; touch \"$1/fetched\"", [repository], cancellation);
        }
        finally
        {
            one.Release();
        }

        if (await repositories.Find(space, productId, commit, cancellation) is null)
        {
            string had = await git.Run(space, new GitCall { Directory = repository, Arguments = ["for-each-ref", "--sort=-committerdate", $"--count={known * 2}", "--format=%(objectname)", "refs/states/", "refs/starts/", "refs/sent/", "refs/heads/lines/"] }, cancellation);
            return new StateFound { Commits = [.. had.Split('\n', StringSplitOptions.RemoveEmptyEntries).Distinct().Take(known)] };
        }

        await git.Run(space, new GitCall { Directory = repository, Arguments = ["update-ref", $"refs/states/{commit}", commit] }, cancellation);
        LfsObject[] named = [.. (await names.Of(space, productId, commit, cancellation: cancellation)).Values.DistinctBy(item => item.Id)];

        if (named.Length == 0)
        {
            return new StateFound { IsPresent = true };
        }

        await using MemoryStream list = new(Encoding.UTF8.GetBytes(string.Concat(named.Select(item => $"{item.Id} {lfs.Location(space, productId, item.Id)[(repository.Length + 1)..]}\n"))));
        CommandResult lacking = await space.Machine.Must(new MachineCommand
        {
            Arguments = ["sh", "-c", "cd \"$1\" && while read -r id file; do [ -f \"$file\" ] || printf '%s %s\\n' \"$id\" \"$(stat -c %s \"lfs/partial/$id\" 2>/dev/null)\"; done", "sh", repository],
            Input = list,
            IsWhole = true
        }, cancellation);
        Dictionary<string, long> missing = lacking.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split(' ')).ToDictionary(parts => parts[0], parts => long.TryParse(parts[1], CultureInfo.InvariantCulture, out long received) ? received : 0);
        return new StateFound
        {
            IsPresent = true,
            Missing = [.. named.Where(item => missing.ContainsKey(item.Id)).Select(item => new LfsPart { Content = new() { Id = item.Id, Size = item.Size }, Received = Math.Min(missing[item.Id], item.Size) })]
        };
    }

    /// <inheritdoc />
    public async Task Take(SuiteSpace space, TakeState request, Stream pack, CancellationToken cancellation = default)
    {
        string productId = request.ProductId.AsId();
        string commit = request.Commit.AsId();
        string repository = space.Repository(productId);
        CommandResult taken = await space.Machine.Run(new MachineCommand
        {
            Arguments = ["git", $"--git-dir={repository}", "-c", "core.hooksPath=/dev/null", "index-pack", "--stdin", "--fix-thin", "--keep"],
            Environment = new Dictionary<string, string> { ["GIT_CONFIG_GLOBAL"] = "/dev/null", ["GIT_CONFIG_NOSYSTEM"] = "1", ["LC_ALL"] = "C.UTF-8" },
            Input = pack
        }, cancellation);

        if (!taken.IsSuccess)
        {
            throw new WorkerException($"The files cannot be read: {taken.Tail}");
        }

        using IDisposable held = await space.Lock(cancellation);

        // Git is told that the commits before this one are left out on purpose.
        await space.Machine.Shell("cd \"$1\" && { grep -qx \"$2\" shallow 2>/dev/null || { { cat shallow 2>/dev/null; printf '%s\\n' \"$2\"; } > shallow.new && mv shallow.new shallow; }; }", [repository, commit], cancellation);
        await git.Run(space, new GitCall { Directory = repository, Arguments = ["update-ref", $"refs/states/{commit}", commit] }, cancellation);

        if (Regex.Match(taken.Output, @"^keep\t([0-9a-f]{40,64})\s*$") is { Success: true } named)
        {
            await space.Machine.Shell("rm -f \"$1/objects/pack/pack-$2.keep\"", [repository, named.Groups[1].Value], cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Take(SuiteSpace space, TakeLfs request, Stream bytes, CancellationToken cancellation = default)
    {
        string script = """
            mkdir -p "$1/lfs/partial" "${3%/*}" && cd "$1/lfs/partial" || exit 1
            [ "$4" = 0 ] && : > "$2"
            [ "$(stat -c %s "$2" 2>/dev/null)" = "$4" ] || { echo "The file was had to another place." >&2; exit 1; }
            cat >> "$2" || exit 1
            size=$(stat -c %s "$2")
            [ "$size" -lt "$5" ] && exit 0
            if [ "$size" != "$5" ] || [ "$(sha256sum < "$2" | cut -c1-64)" != "$2" ]; then rm -f "$2"; echo "The file arrived damaged." >&2; exit 1; fi
            mv "$2" "$3"
            """;
        string productId = request.ProductId.AsId();
        string id = request.Content.Id.AsId();
        CommandResult taken = await space.Machine.Run(new MachineCommand
        {
            Arguments = ["sh", "-c", script, "sh", space.Repository(productId), id, lfs.Location(space, productId, id), $"{request.Offset}", $"{request.Content.Size}"],
            Input = bytes
        }, cancellation);

        if (!taken.IsSuccess)
        {
            throw new WorkerException(taken.Tail);
        }
    }

    /// <inheritdoc />
    public async Task<PushMade> Make(SuiteSpace space, MakePush request, CancellationToken cancellation = default)
    {
        string changeId = request.ChangeId.AsId();
        ChangeCopy copy = await copies.Find(space, changeId, cancellation) ?? throw new WorkerException("The change has no copy.");
        (string commit, string start) = await copies.Look(space, copy, request.IsUnderWay, cancellation);
        PushMade made = new() { ProductId = copy.ProductId, Base = start };

        if (commit == start)
        {
            return made;
        }

        string? sent = request.IsFromStart ? null : await repositories.Find(space, copy.ProductId, Sent(changeId), cancellation);

        if (sent == commit)
        {
            return made with { Commit = commit };
        }

        string script = """
            mkdir -p "$1" && rm -f "$1"/* || exit 1
            { printf '%s\n^%s\n' "$3" "$4"; [ -z "$5" ] || printf '^%s\n' "$5"; } | git --git-dir="$2" pack-objects --revs --thin --delta-base-offset --quiet --stdout > "$1/$3.new" || exit 1
            mv "$1/$3.new" "$1/$3.pack" && stat -c %s "$1/$3.pack"
            """;
        string size = await space.Machine.Shell(script, [space.Outgoing(changeId), space.Repository(copy.ProductId), commit, start, sent ?? ""], cancellation);
        return made with { Commit = commit, Size = long.Parse(size.Trim(), CultureInfo.InvariantCulture) };
    }

    /// <inheritdoc />
    public async Task<PushMade> Left(SuiteSpace space, FindPush request, CancellationToken cancellation = default)
    {
        string changeId = request.ChangeId.AsId();
        string[] found = (await space.Machine.Shell("for file in \"$1\"/*.pack; do [ -f \"$file\" ] && stat -c '%s %n' \"$file\"; done; true", [space.Outgoing(changeId)], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        if (found is not [string only] || await copies.Find(space, changeId, cancellation) is not { } copy)
        {
            return new PushMade();
        }

        string[] facts = only.Split(' ', 2);
        string commit = Path.GetFileNameWithoutExtension(facts[1]);
        return await repositories.Find(space, copy.ProductId, $"{commit}^1", cancellation) is { } start
            ? new PushMade { ProductId = copy.ProductId, Commit = commit, Base = start, Size = long.Parse(facts[0], CultureInfo.InvariantCulture) }
            : new PushMade();
    }

    /// <inheritdoc />
    public async Task End(SuiteSpace space, EndPush request, CancellationToken cancellation = default)
    {
        string changeId = request.ChangeId.AsId();

        if (request.Commit is not null && await copies.Find(space, changeId, cancellation) is { } copy)
        {
            await git.Run(space, new GitCall { Directory = space.Repository(copy.ProductId), Arguments = ["update-ref", Sent(changeId), request.Commit.AsId()] }, cancellation);
        }

        await space.Machine.Shell("rm -rf \"$1\"", [space.Outgoing(changeId)], cancellation);
    }

    /// <inheritdoc />
    public async Task Read(SuiteSpace space, ReadPart request, Stream output, CancellationToken cancellation = default)
    {
        string file = request.ChangeId is { } change
            ? $"{space.Outgoing(change)}/{request.Id.AsId()}.pack"
            : lfs.Location(space, (request.ProductId ?? throw new WorkerException("Nothing says what is read.")).AsId(), request.Id.AsId());
        CommandResult read = await space.Machine.Run(new MachineCommand { Arguments = ["sh", "-c", "[ -f \"$1\" ] || exit 1; tail -c \"+$(($2 + 1))\" \"$1\" 2>/dev/null | head -c \"$3\"", "sh", file, $"{request.Offset}", $"{request.Length}"], Output = output }, cancellation);

        if (!read.IsSuccess)
        {
            throw new WorkerException("What was to be sent is no longer there.");
        }
    }

    /// <inheritdoc />
    public Task Keep(SuiteSpace space, KeepLine request, CancellationToken cancellation = default)
        => git.Run(space, new GitCall { Directory = space.Repository(request.ProductId), Arguments = ["update-ref", $"refs/heads/lines/{request.LineId.AsId()}", request.Commit.AsId()] }, cancellation);

    private string Sent(string changeId)
        => $"refs/sent/{changeId.AsId()}";
}
