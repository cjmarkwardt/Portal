namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The commits of states and the files of them, served from a suite's repositories without being written anywhere.
/// </summary>
internal interface ISourceStore
{
    /// <summary>Finds the commits of some states.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The states.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>The commits.</returns>
    Task<SourcesFound> Find(SuiteSpace space, FindSources request, CancellationToken cancellation = default);

    /// <summary>Writes the content of one file.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">Which content.</param>
    /// <param name="output">Where it is written.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>Whether all of it was written.</returns>
    Task<bool> Read(SuiteSpace space, ReadSource request, Stream output, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="lfs">Git LFS.</param>
/// <param name="repositories">The repositories.</param>
internal sealed class SourceStore(IGit git, ILfs lfs, IRepositoryStore repositories) : ISourceStore
{
    /// <inheritdoc />
    public async Task<SourcesFound> Find(SuiteSpace space, FindSources request, CancellationToken cancellation = default)
    {
        List<SourceState> found = [];

        foreach (TreeSource source in request.Sources)
        {
            string commit = await repositories.Resolve(space, source.Tree, cancellation);
            found.Add(new SourceState
            {
                ProductId = source.Tree.ProductId,
                Name = source.Name.AsName(),
                LineId = source.LineId,
                Commit = commit,
                IsMerged = await repositories.Find(space, source.Tree.ProductId, $"refs/heads/lines/{source.LineId.AsId()}", cancellation) == commit
            });
        }

        return new SourcesFound { Sources = found };
    }

    /// <inheritdoc />
    public async Task<bool> Read(SuiteSpace space, ReadSource request, Stream output, CancellationToken cancellation = default)
    {
        string id = request.Object.AsId();
        CommandResult result = request.IsLfs
            ? await space.Machine.Run(new MachineCommand { Arguments = ["tail", "-c", $"+{request.Offset + 1}", lfs.Location(space, request.ProductId.AsId(), id)], Output = output }, cancellation)
            : await git.Try(space, new GitCall { Directory = space.Repository(request.ProductId.AsId()), Arguments = ["cat-file", "blob", id], Output = output }, cancellation);
        return result.IsSuccess;
    }
}
