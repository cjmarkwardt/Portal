namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Finds files of states by name or content, ending as soon as as many were found as are shown.
/// </summary>
internal interface ITreeSearch
{
    /// <summary>Finds files by name or content.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">What to find.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The hits.</returns>
    Task<SearchHits> Search(SuiteSpace space, SearchTree request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="repositories">The repositories.</param>
internal sealed class TreeSearch(IGit git, IRepositoryStore repositories) : ITreeSearch
{
    private readonly int shown = 200;

    private readonly int shownText = 300;

    // What git counts as binary for its size, which its grep does not go by.
    private readonly long bigFile = 10 * 1024 * 1024;

    // A program takes only so much in arguments. Big files past it are searched too, unless they are binary anyway.
    private readonly int argumentLimit = 1024 * 1024;

    private readonly BoundedCache<IReadOnlyList<string>> big = new(100_000, paths => paths.Count + 1);

    /// <inheritdoc />
    public async Task<SearchHits> Search(SuiteSpace space, SearchTree request, CancellationToken cancellation = default)
    {
        string commit = await repositories.Resolve(space, request.Tree, cancellation);
        string directory = space.Repository(request.Tree.ProductId);
        return request.Query.Length == 0 ? new SearchHits()
            : new SearchHits { Hits = request.Contents ? await Contents(space, directory, commit, request.Query, cancellation) : await Names(space, directory, commit, request.Query, cancellation) };
    }

    private async Task<IReadOnlyList<SearchHit>> Names(SuiteSpace space, string directory, string commit, string query, CancellationToken cancellation)
    {
        List<SearchHit> hits = [];

        bool Take(string path)
        {
            if (path.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                hits.Add(new SearchHit { Path = path });
            }

            return hits.Count < shown;
        }

        await git.Parts(space, new GitCall { Directory = directory, Arguments = ["ls-tree", "-r", "-z", "--name-only", commit] }, "\0", Take, cancellation);
        return hits;
    }

    private async Task<IReadOnlyList<SearchHit>> Contents(SuiteSpace space, string directory, string commit, string query, CancellationToken cancellation)
    {
        IReadOnlyList<string> left = await big.Get($"{directory} {commit}", () => Big(space, directory, commit, cancellation), cancellation);
        int length = 0;
        IEnumerable<string> excluded = left.TakeWhile(path => (length += path.Length + 32) < argumentLimit).Select(path => $":(exclude,literal){path}");
        List<SearchHit> hits = [];
        List<string> parts = [];

        // Each hit is the state and path, the line's number and the line.
        bool Take(string part)
        {
            parts.Add(part);

            if (parts.Count == 3)
            {
                string text = parts[2].TrimEnd('\r');
                hits.Add(new SearchHit { Path = parts[0][(commit.Length + 1)..], Line = int.Parse(parts[1], CultureInfo.InvariantCulture), Text = text.Length > shownText ? text[..shownText] : text });
                parts.Clear();
            }

            return hits.Count < shown;
        }

        GitCall call = new() { Directory = directory, Arguments = ["grep", "-n", "-I", "-i", "-F", "-z", "-e", query, commit, "--", .. excluded] };
        await using PartStream found = new("\0\0\n", 64 * 1024, Take);
        CommandResult result = await git.Pour(space, call, found, cancellation);
        return result.ExitCode is 0 or 1 ? hits : throw new WorkerException($"git grep failed: {result.Tail}");
    }

    private async Task<IReadOnlyList<string>> Big(SuiteSpace space, string directory, string commit, CancellationToken cancellation)
    {
        List<string> paths = [];

        bool Take(string entry)
        {
            if (TreeLine.Parse(entry) is { IsFile: true } line && line.Size > bigFile)
            {
                paths.Add(line.Path);
            }

            return true;
        }

        await git.Parts(space, new GitCall { Directory = directory, Arguments = ["ls-tree", "-r", "-l", "-z", commit] }, "\0", Take, cancellation);
        return paths;
    }
}
