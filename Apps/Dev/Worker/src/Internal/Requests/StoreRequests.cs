namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// What is done with repositories and copies.
/// </summary>
/// <param name="sandbox">Opens suites.</param>
/// <param name="repositories">The repositories.</param>
/// <param name="copies">The copies.</param>
/// <param name="reader">Reads states.</param>
/// <param name="actions">Reads the actions of states.</param>
/// <param name="backups">Backs up and restores.</param>
/// <param name="importer">Imports repositories.</param>
/// <param name="queue">The jobs.</param>
/// <param name="engine">Holds conversations.</param>
/// <param name="updates">Updates done away from the server.</param>
internal sealed class StoreRequests(ISandbox sandbox, IRepositoryStore repositories, ICopyStore copies, ITreeReader reader, IActionsReader actions, IBackupStore backups, IImporter importer, IJobQueue queue, IEngine engine, ILocalUpdates updates) : IRequestGroup
{
    /// <inheritdoc />
    public void Register(IRoutes routes)
    {
        routes.Add<CreateRepository>(async (request, cancellation) => await repositories.Create(await Open(request.Suite, cancellation), request.ProductId, request.LineId, cancellation));
        routes.Add<CreateBranch>(async (request, cancellation) => await repositories.Branch(await Open(request.Suite, cancellation), request.ProductId, request.LineId, request.FromLineId, cancellation));
        routes.Add<GetHead, TextResult>(async (request, cancellation) => new TextResult { Text = await repositories.Head(await Open(request.Suite, cancellation), request.ProductId, request.LineId, cancellation) });
        routes.Add<Checkpoint, CheckpointResult>(Commit);
        routes.Add<CountBehind, BehindCounts>(Count);
        routes.Add<PinChange>(Pin);
        routes.Add<MoveChange, ChangeMoved>(Move);
        routes.Add<ApplyWork, CheckpointResult>(Apply);
        routes.Add<PrepareUpdate, PreparedUpdate>(async (request, cancellation) => await updates.Prepare(await Open(request.Suite, cancellation), request, cancellation));
        routes.Add<ApplyUpdate, CheckpointResult>(async (request, cancellation) => await updates.Apply(await Open(request.Work.Suite, cancellation), request, cancellation));
        routes.Add<AbortUpdate>(async (request, cancellation) => await updates.Abort(await Open(request.Suite, cancellation), request.ChangeId, cancellation));
        routes.Add<ImportFolder>(Import);
        routes.Add<ImportRepository, ImportResult>(async (request, cancellation) => await importer.Import(await Open(request.Suite, cancellation), request, cancellation));
        routes.Add<CancelImport>(async (request, _) => await importer.Cancel(request.ProductId));
        routes.Add<DeleteCopy>(DeleteCopy);
        routes.Add<DeleteRepository>(DeleteRepository);
        routes.Add<DeleteSuiteData>(DeleteSuite);
        routes.Add<ListTree, FileList>(async (request, cancellation) => await reader.List(await Open(request.Suite, cancellation), request, cancellation));
        routes.Add<ReadTreeFile, FileContent>(async (request, cancellation) => await reader.Read(await Open(request.Suite, cancellation), request, cancellation));
        routes.Add<SearchTree, SearchHits>(async (request, cancellation) => await reader.Search(await Open(request.Suite, cancellation), request, cancellation));
        routes.Add<DiffChange, ChangedFiles>(async (request, cancellation) => await reader.Diff(await Open(request.Suite, cancellation), request, cancellation));
        routes.Add<GetPatch, TextResult>(async (request, cancellation) => await reader.Patch(await Open(request.Suite, cancellation), request, cancellation));
        routes.Add<ReadActions, ActionsFile>(async (request, cancellation) =>
        {
            SuiteSpace space = await Open(request.Suite, cancellation);
            return await actions.Read(space, request.Tree.ProductId, await repositories.Resolve(space, request.Tree, cancellation), cancellation);
        });
        routes.Add<ExportSources, SourceManifest>(async (request, cancellation) => await reader.Export(await Open(request.Suite, cancellation), request, cancellation));
        routes.Add<ZipTree>(async (request, cancellation) => await reader.Zip(await Open(request.Suite, cancellation), request, cancellation));
        routes.Add<BackUpSuite>(async (request, cancellation) => await backups.BackUp(await Open(request.Suite, cancellation), request.Destination, cancellation));
        routes.Add<RestoreSuiteData>(Restore);
    }

    private Task<SuiteSpace> Open(SuiteRef suite, CancellationToken cancellation)
        => sandbox.Open(suite, cancellation);

    private async Task<CheckpointResult> Commit(Checkpoint request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);
        return await copies.Find(space, request.ChangeId, cancellation) is { } copy
            ? await copies.Checkpoint(space, copy, request.Title, request.Credits, cancellation)
            : new CheckpointResult();
    }

    private async Task<BehindCounts> Count(CountBehind request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);
        return new BehindCounts { Changes = await repositories.Missing(space, request.ProductId, request.LineId, request.ChangeIds, cancellation) };
    }

    private async Task Pin(PinChange request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);
        await copies.Pin(space, request.ChangeId, request.ProductId, request.LineId, request.Moves, cancellation);
    }

    private async Task<ChangeMoved> Move(MoveChange request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);
        bool IsBusy() => queue.Any(job => job.Suite.Id == request.Suite.Id && job.Work is { Kind: JobKind.Work or JobKind.Merge or JobKind.Update } work && work.ChangeId == request.ChangeId);
        return new ChangeMoved { Moved = await copies.Move(space, request.ChangeId, request.ProductId, request.LineId, IsBusy, cancellation) };
    }

    private async Task<CheckpointResult> Apply(ApplyWork request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);
        ChangeCopy copy = await copies.Ensure(space, request.ChangeId, request.Product, cancellation);
        await copies.Abort(space, copy, cancellation);
        await copies.Apply(space, copy, request, cancellation);
        return await copies.Checkpoint(space, copy, request.Title, request.Credits, cancellation);
    }

    // A line is imported through a copy of its own, so that large files and ignored files are treated as anywhere else.
    private async Task Import(ImportFolder request, CancellationToken cancellation)
    {
        if (!Directory.Exists(request.Folder))
        {
            throw new WorkerException($"There is no folder {request.Folder}.");
        }

        SuiteSpace space = await Open(request.Suite, cancellation);
        await repositories.Create(space, request.ProductId, request.LineId, cancellation);
        string changeId = request.ChangeId ?? $"import-{Guid.NewGuid():N}";
        ChangeCopy? existing = await copies.Find(space, changeId, cancellation);
        ChangeCopy copy = await copies.Ensure(space, changeId, new ProductSource { ProductId = request.ProductId, Name = existing?.Name ?? "product", LineId = request.LineId }, cancellation);

        try
        {
            string head = await repositories.Head(space, request.ProductId, request.LineId, cancellation);
            await copies.Restart(space, copy, cancellation);
            await copies.Replace(space, copy, request.Folder, cancellation);
            CheckpointResult checkpoint = await copies.Checkpoint(space, copy, "Import", [], cancellation);

            if (request.ChangeId is null && !await repositories.Advance(space, request.ProductId, request.LineId, checkpoint.Commit!, head, cancellation))
            {
                throw new WorkerException("The line changed while it was imported.");
            }
        }
        finally
        {
            if (request.ChangeId is null)
            {
                await copies.Delete(space, changeId, CancellationToken.None);
            }
        }
    }

    private async Task Restore(RestoreSuiteData request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);
        await RemoveEnvironments(space, cancellation);
        await backups.Restore(space, request.Source, cancellation);
    }

    private async Task<string[]> RemoveEnvironments(SuiteSpace space, CancellationToken cancellation)
    {
        string[] changes = (await space.Machine.Shell("ls -1 \"$1/gits\" 2>/dev/null; true", [space.Root], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        foreach (string change in changes)
        {
            await sandbox.Remove(space, change, cancellation);
        }

        return changes;
    }

    private async Task DeleteCopy(DeleteCopy request, CancellationToken cancellation)
    {
        await queue.Cancel(job => job.Suite.Id == request.Suite.Id && job.Work?.ChangeId == request.ChangeId, cancellation);
        SuiteSpace space = await Open(request.Suite, cancellation);
        await sandbox.Remove(space, request.ChangeId, cancellation);
        await copies.Delete(space, request.ChangeId, cancellation);
        await engine.Forget(request.ChangeId, cancellation);
    }

    private async Task DeleteRepository(DeleteRepository request, CancellationToken cancellation)
    {
        await queue.Cancel(job => job.Suite.Id == request.Suite.Id && (job.Work?.Product.ProductId ?? job.Script?.Product.ProductId ?? job.Build?.ProductId) == request.ProductId, cancellation);
        SuiteSpace space = await Open(request.Suite, cancellation);

        foreach (string change in await copies.DeleteProduct(space, request.ProductId, cancellation))
        {
            await sandbox.Remove(space, change, cancellation);
            await engine.Forget(change, cancellation);
        }

        await sandbox.RemoveProduct(space, request.ProductId, cancellation);
    }

    private async Task DeleteSuite(DeleteSuiteData request, CancellationToken cancellation)
    {
        await queue.Cancel(job => job.Suite.Id == request.Suite.Id, cancellation);
        SuiteSpace space = await Open(request.Suite, cancellation);

        foreach (string change in await RemoveEnvironments(space, cancellation))
        {
            await engine.Forget(change, cancellation);
        }

        await sandbox.Delete(request.Suite, cancellation);
    }
}
