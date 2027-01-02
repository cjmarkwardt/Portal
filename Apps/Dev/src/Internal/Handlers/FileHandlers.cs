namespace Markwardt.Portal.Dev;

/// <summary>Requests about files.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="browser">Finds states of files.</param>
/// <param name="worker">The worker.</param>
internal sealed class FileHandlers(IStore store, IGuard guard, IBrowser browser, IWorkerClient worker) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Add<ListFiles, FileList>(async (request, caller, cancellation) =>
        {
            Browsed target = await store.Run(() => browser.Find(request.Target, caller), cancellation);
            return await worker.Send(new ListTree { Suite = target.Suite, Tree = target.Tree, Path = Safe(request.Path, true) }, cancellation);
        });
        rpc.Add<ReadFile, FileContent>(async (request, caller, cancellation) =>
        {
            Browsed target = await store.Run(() => browser.Find(request.Target, caller), cancellation);
            return await worker.Send(new ReadTreeFile { Suite = target.Suite, Tree = target.Tree, Path = Safe(request.Path, false) }, cancellation);
        });
        rpc.Add<SearchFiles, SearchHits>(async (request, caller, cancellation) =>
        {
            Browsed target = await store.Run(() => browser.Find(request.Target, caller), cancellation);
            return string.IsNullOrEmpty(request.Query)
                ? new SearchHits()
                : await worker.Send(new SearchTree { Suite = target.Suite, Tree = target.Tree, Query = request.Query, Contents = request.Contents }, cancellation);
        });
        rpc.Add<GetChangedFiles, ChangedFiles>(async (request, caller, cancellation) =>
        {
            DiffChange? diff = await Altered(request.ChangeId, caller, cancellation);
            return diff is null ? new ChangedFiles() : await worker.Send(diff with { Known = request.Known }, cancellation);
        });
        rpc.Add<GetFileDiff, FileDiff>(async (request, caller, cancellation) =>
        {
            DiffChange? diff = await Altered(request.ChangeId, caller, cancellation);
            return diff is null ? new FileDiff()
                : await worker.Send(new DiffFile { Suite = diff.Suite, ProductId = diff.ProductId, ChangeId = diff.ChangeId, LineId = diff.LineId, Path = Safe(request.Path, false) }, cancellation);
        });
    }

    // What to ask of a change whose files the caller may see, or null where it has none.
    private Task<DiffChange?> Altered(string changeId, Caller caller, CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                (SuiteState suite, ProductData product, ChangeData change) = guard.Readable(changeId, caller);
                guard.Require(suite, caller, PermissionKeys.SeeFiles, product);
                return change.HasCopy && change.LineId is not null
                    ? new DiffChange { Suite = suite.Ref, ProductId = product.Id, ChangeId = change.Id, LineId = change.LineId }
                    : null;
            },
            cancellation);

    private string Safe(string path, bool mayBeRoot)
        => (mayBeRoot && path.Length == 0) || Paths.IsSafe(path) ? path : throw new DevException("That is not a path of the product.");
}
