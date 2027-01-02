namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The repositories of products, one bare repository each, with a branch per line and per change.
/// </summary>
internal interface IRepositoryStore
{
    /// <summary>Makes a product's repository with its first line, unless it is there.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is there.</returns>
    Task Create(SuiteSpace space, string productId, string lineId, CancellationToken cancellation = default);

    /// <summary>Makes a new repository in a folder, with its first line holding nothing.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="repository">The folder.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The line's first commit.</returns>
    Task<string> Initialize(SuiteSpace space, string repository, string lineId, CancellationToken cancellation = default);

    /// <summary>Makes a line from another, unless it is there.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="lineId">The new line.</param>
    /// <param name="fromLineId">The line it starts from.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is there.</returns>
    Task Branch(SuiteSpace space, string productId, string lineId, string fromLineId, CancellationToken cancellation = default);

    /// <summary>Gets the commit a line is at.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The commit.</returns>
    Task<string> Head(SuiteSpace space, string productId, string lineId, CancellationToken cancellation = default);

    /// <summary>Gets the commit a reference or commit names.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="name">A reference or commit.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The commit, or null when there is none.</returns>
    Task<string?> Find(SuiteSpace space, string productId, string name, CancellationToken cancellation = default);

    /// <summary>Gets the commit of a state.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="tree">The state.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The commit.</returns>
    Task<string> Resolve(SuiteSpace space, TreeRef tree, CancellationToken cancellation = default);

    /// <summary>Moves a line to a commit, unless it has moved since.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="commit">Where to.</param>
    /// <param name="expected">Where it must be now.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Whether it moved.</returns>
    Task<bool> Advance(SuiteSpace space, string productId, string lineId, string commit, string expected, CancellationToken cancellation = default);

    /// <summary>Finds, for changes of a line, the changes merged into it that they do not have.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="changeIds">The changes.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Their ids for each change, leaving out one with no commit recorded.</returns>
    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> Missing(SuiteSpace space, string productId, string lineId, IReadOnlyList<string> changeIds, CancellationToken cancellation = default);

    /// <summary>Records a commit as what a change brought to its line, so that it can be shown.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is recorded.</returns>
    Task Mark(SuiteSpace space, string productId, string changeId, string commit, CancellationToken cancellation = default);

    /// <summary>Removes the states kept of a change beside its branch: what an update of it was prepared as and, once it ended, what was seen of its work.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="hasEnded">Whether the change was merged or deleted.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once they are gone.</returns>
    Task Drop(SuiteSpace space, string changeId, bool hasEnded, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
internal sealed class RepositoryStore(IGit git) : IRepositoryStore
{
    // The record of the update goes last, so that what was cut off is done again.
    private readonly string drop = """
        [ -e "$2" ] || [ "$4" = ended ] || exit 0
        for repository in "$1"/repos/*.git; do
          [ -d "$repository" ] || continue
          { echo "delete refs/updating/$3"; [ "$4" != ended ] || printf "delete refs/%s/$3\n" looking pushed; } | git --git-dir="$repository" update-ref --stdin || exit 1
        done
        rm -f "$2"
        """;

    // By the number of changes, as their names are what takes memory.
    private readonly BoundedCache<IReadOnlyList<string>> lacked = new(200_000, changes => changes.Count + 1);

    /// <inheritdoc />
    public async Task Create(SuiteSpace space, string productId, string lineId, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string repository = space.Repository(productId);
        string branch = Line(lineId);

        if (await Find(space, productId, branch, cancellation) is not null)
        {
            return;
        }

        await Initialize(space, repository, lineId, cancellation);
    }

    /// <inheritdoc />
    public async Task<string> Initialize(SuiteSpace space, string repository, string lineId, CancellationToken cancellation = default)
    {
        string branch = Line(lineId);
        await space.Machine.Shell("git init --bare --quiet --initial-branch=main \"$1\"", [repository], cancellation);
        string tree = (await git.Run(space, new GitCall { Directory = repository, Arguments = ["hash-object", "-t", "tree", "-w", "--stdin"], Input = "" }, cancellation)).Trim();
        string commit = (await git.Run(space, new GitCall { Directory = repository, Arguments = ["commit-tree", tree, "-m", "Start"] }, cancellation)).Trim();
        await git.Run(space, new GitCall { Directory = repository, Arguments = ["update-ref", branch, commit] }, cancellation);
        await git.Run(space, new GitCall { Directory = repository, Arguments = ["symbolic-ref", "HEAD", branch] }, cancellation);
        return commit;
    }

    /// <inheritdoc />
    public async Task Branch(SuiteSpace space, string productId, string lineId, string fromLineId, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string branch = Line(lineId);

        if (await Find(space, productId, branch, cancellation) is null)
        {
            await git.Run(space, new GitCall { Directory = space.Repository(productId), Arguments = ["update-ref", branch, await Head(space, productId, fromLineId, cancellation)] }, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task<string> Head(SuiteSpace space, string productId, string lineId, CancellationToken cancellation = default)
        => await Find(space, productId, Line(lineId), cancellation) ?? throw new WorkerException("The line has no repository.");

    /// <inheritdoc />
    public async Task<string?> Find(SuiteSpace space, string productId, string name, CancellationToken cancellation = default)
    {
        CommandResult result = await git.Try(space, new GitCall { Directory = space.Repository(productId), Arguments = ["rev-parse", "--verify", "--quiet", "--end-of-options", $"{name}^{{commit}}"] }, cancellation);
        return result.IsSuccess ? result.Output.Trim() : null;
    }

    /// <inheritdoc />
    public async Task<string> Resolve(SuiteSpace space, TreeRef tree, CancellationToken cancellation = default)
    {
        if (tree.Commit is not null)
        {
            return await Find(space, tree.ProductId, tree.Commit, cancellation) ?? throw new WorkerException("There is no such commit.");
        }

        if (tree.ChangeId is not null)
        {
            if (await Find(space, tree.ProductId, $"refs/heads/changes/{tree.ChangeId.AsId()}", cancellation) is { } change)
            {
                return change;
            }

            if (tree.LineId is null)
            {
                throw new WorkerException("The change has no copy yet.");
            }
        }

        return await Head(space, tree.ProductId, tree.LineId ?? throw new WorkerException("Nothing says which state."), cancellation);
    }

    /// <inheritdoc />
    public async Task<bool> Advance(SuiteSpace space, string productId, string lineId, string commit, string expected, CancellationToken cancellation = default)
        => (await git.Try(space, new GitCall { Directory = space.Repository(productId), Arguments = ["update-ref", Line(lineId), commit, expected] }, cancellation)).IsSuccess;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> Missing(SuiteSpace space, string productId, string lineId, IReadOnlyList<string> changeIds, CancellationToken cancellation = default)
    {
        string line = await Head(space, productId, lineId, cancellation);
        string repository = space.Repository(productId);
        string prefix = "refs/heads/changes/";
        Dictionary<string, string> commits = [];

        // What the line has merged is marked apart from its commits, so the marks are a part of its state.
        using IncrementalHash marks = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        bool Take(string entry)
        {
            if (entry.StartsWith(prefix, StringComparison.Ordinal))
            {
                string[] parts = entry[prefix.Length..].Split(' ');
                commits[parts[0]] = parts[1];
            }
            else
            {
                marks.AppendData(Encoding.UTF8.GetBytes(entry + "\n"));
            }

            return true;
        }

        await git.Parts(space, new GitCall { Directory = repository, Arguments = ["for-each-ref", "--format=%(refname) %(objectname)", prefix, "refs/merged/"] }, "\n", Take, cancellation);
        string merges = Convert.ToHexStringLower(marks.GetHashAndReset());
        Dictionary<string, IReadOnlyList<string>> lacking = [];

        // Many changes start from the same commit, which is asked about once.
        foreach (IGrouping<string, string> at in changeIds.Where(commits.ContainsKey).GroupBy(change => commits[change]))
        {
            IReadOnlyList<string> missing = await lacked.Get(
                $"{repository} {line} {at.Key} {merges}",
                async () =>
                {
                    string merged = await git.Run(space, new GitCall { Directory = repository, Arguments = ["for-each-ref", "--format=%(refname)", $"--merged={line}", $"--no-merged={at.Key}", "refs/merged/"] }, cancellation);
                    return [.. merged.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(reference => reference["refs/merged/".Length..])];
                },
                cancellation);

            foreach (string change in at)
            {
                lacking[change] = missing;
            }
        }

        return lacking;
    }

    /// <inheritdoc />
    public Task Mark(SuiteSpace space, string productId, string changeId, string commit, CancellationToken cancellation = default)
        => git.Run(space, new GitCall { Directory = space.Repository(productId), Arguments = ["update-ref", $"refs/merged/{changeId.AsId()}", commit] }, cancellation);

    /// <inheritdoc />
    public Task Drop(SuiteSpace space, string changeId, bool hasEnded, CancellationToken cancellation = default)
        => space.Machine.Shell(drop, [space.Root, space.Update(changeId), changeId.AsId(), hasEnded ? "ended" : ""], cancellation);

    private string Line(string lineId)
        => $"refs/heads/lines/{lineId.AsId()}";
}
