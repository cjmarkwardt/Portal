namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// What is done with repositories and copies.
/// </summary>
/// <param name="sandbox">Opens suites.</param>
/// <param name="repositories">The repositories.</param>
/// <param name="copies">The copies of a runner's changes.</param>
/// <param name="branches">The server's changes, which have no copies.</param>
/// <param name="options">Whether it is a runner's worker.</param>
/// <param name="reader">Reads states.</param>
/// <param name="actions">Reads the actions of states.</param>
/// <param name="backups">Backs up and restores.</param>
/// <param name="importer">Imports repositories.</param>
/// <param name="queue">The jobs.</param>
/// <param name="engine">Holds conversations.</param>
/// <param name="updates">Updates done away from the server.</param>
/// <param name="sources">Lists files to be served.</param>
/// <param name="tidier">Removes what nothing needs.</param>
/// <param name="lfs">Says where large files are.</param>
internal sealed class StoreRequests(ISandbox sandbox, IRepositoryStore repositories, ICopyStore copies, ITreeReader reader, IActionsReader actions, IBackupStore backups, IImporter importer, IJobQueue queue, IEngine engine, ILocalUpdates updates, ISourceStore sources, ITidier tidier, IChangeBranches branches, ILfs lfs, WorkerOptions options) : IRequestGroup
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
        routes.Add<LandFix, ChangeMoved>(Land);
        routes.Add<ForgetConversations>((request, cancellation) => engine.Forget(request.ChangeId, cancellation));
        routes.Add<DeleteRepository>(DeleteRepository);
        routes.Add<ApplyMerge, MergeOutcome>(async (request, cancellation) => await updates.Merge(await Open(request.Work.Suite, cancellation), request, cancellation));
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
        routes.Add<ListSources, SourceListing>(async (request, cancellation) => await sources.List(await Open(request.Suite, cancellation), request, cancellation));
        routes.Add<FindLfs, LfsFound>(Find);
        routes.Add<TidySuite>(Tidy);
        routes.Add<FreeCopy, CopyFreed>(Free);
        routes.Add<ZipTree>(async (request, cancellation) => await reader.Zip(await Open(request.Suite, cancellation), request, cancellation));
        routes.Add<BackUpSuite>(async (request, cancellation) => await backups.BackUp(await Open(request.Suite, cancellation), request.Destination, request.Previous, cancellation));
        routes.Add<RestoreSuiteData>(Restore);
    }

    private Task<SuiteSpace> Open(SuiteRef suite, CancellationToken cancellation)
        => sandbox.Open(suite, cancellation);

    private async Task<LfsFound> Find(FindLfs request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);
        Dictionary<string, long> sizes = [];

        foreach (string id in request.Ids.Distinct().Where(id => id.Length == 64 && id.All(char.IsAsciiHexDigitLower)))
        {
            if (new FileInfo(lfs.Location(space, request.ProductId.AsId(), id)) is { Exists: true, LinkTarget: null } file)
            {
                sizes[id] = file.Length;
            }
        }

        return new LfsFound { Sizes = sizes };
    }

    private async Task<CheckpointResult> Commit(Checkpoint request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);
        if (await copies.Find(space, request.ChangeId, cancellation) is not { } copy)
        {
            return request.LineId is { } line ? await branches.Checkpoint(space, request.ChangeId, request.ProductId, line, cancellation) : new CheckpointResult();
        }

        return request.IsUnderWay
            ? new CheckpointResult { Commit = await copies.Look(space, copy, cancellation), HasChanges = true }
            : await copies.Checkpoint(space, copy, request.Title, request.Credits, cancellation);
    }

    private async Task<BehindCounts> Count(CountBehind request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);
        return new BehindCounts { Changes = await repositories.Missing(space, request.ProductId, request.LineId, request.ChangeIds, cancellation) };
    }

    // Asked again after it was done, such as when the module stopped before it heard, it says it was done.
    private async Task<ChangeMoved> Land(LandFix request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);

        if (!await repositories.Advance(space, request.ProductId, request.LineId, request.Commit, request.Head, cancellation)
            && await repositories.Head(space, request.ProductId, request.LineId, cancellation) != request.Commit)
        {
            return new ChangeMoved { Moved = false };
        }

        await repositories.Mark(space, request.ProductId, request.ChangeId, request.Commit, cancellation);
        return new ChangeMoved { Moved = true };
    }

    private async Task Pin(PinChange request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);
        await branches.Pin(space, request.ChangeId, request.ProductId, request.LineId, request.Moves, cancellation);
    }

    private async Task<ChangeMoved> Move(MoveChange request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);
        bool IsBusy() => queue.Any(job => job.Suite.Id == request.Suite.Id && job.Work is { Kind: JobKind.Work or JobKind.Merge or JobKind.Update } work && work.ChangeId == request.ChangeId);
        return new ChangeMoved { Moved = await branches.Move(space, request.ChangeId, request.ProductId, request.LineId, IsBusy, cancellation) };
    }

    private async Task<CheckpointResult> Apply(ApplyWork request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);
        return await branches.Apply(space, request, cancellation);
    }

    // A runner imports through a copy, so that the ignored files of an earlier one, such as what was built, are there.
    private async Task Import(ImportFolder request, CancellationToken cancellation)
    {
        if (!Directory.Exists(request.Folder))
        {
            throw new WorkerException($"There is no folder {request.Folder}.");
        }

        SuiteSpace space = await Open(request.Suite, cancellation);
        await repositories.Create(space, request.ProductId, request.LineId, cancellation);

        if (!options.IsRunner)
        {
            await branches.Import(space, request, cancellation);
            return;
        }

        string changeId = request.ChangeId ?? $"import-{Guid.NewGuid():N}";
        ChangeCopy? existing = await copies.Find(space, changeId, cancellation);
        ChangeCopy copy = await copies.Ensure(space, changeId, new ProductSource { ProductId = request.ProductId, Name = existing?.Name ?? "product", LineId = request.LineId, CarriedFrom = request.StartFrom }, cancellation);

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

    private bool IsWorkedOn(SuiteRef suite, string changeId)
        => queue.Any(job => job.Suite.Id == suite.Id && (job.Work?.ChangeId == changeId || job.Script?.ChangeId == changeId));

    private async Task Tidy(TidySuite request, CancellationToken cancellation)
        => await tidier.Tidy(await Open(request.Suite, cancellation), request.Keep, () => queue.Any(job => job.Suite.Id == request.Suite.Id), change => IsWorkedOn(request.Suite, change), cancellation);

    private async Task<CopyFreed> Free(FreeCopy request, CancellationToken cancellation)
    {
        SuiteSpace space = await Open(request.Suite, cancellation);
        bool isFreed = await copies.Free(space, request.ChangeId, () => IsWorkedOn(request.Suite, request.ChangeId), cancellation);

        // What the AI said is kept, so that the conversation goes on with a copy made again.
        if (isFreed)
        {
            await sandbox.Remove(space, request.ChangeId, cancellation);
        }

        return new CopyFreed { IsFreed = isFreed };
    }

    private async Task DeleteCopy(DeleteCopy request, CancellationToken cancellation)
    {
        await queue.Cancel(job => job.Suite.Id == request.Suite.Id && job.Work?.ChangeId == request.ChangeId, cancellation);
        SuiteSpace space = await Open(request.Suite, cancellation);
        await sandbox.Remove(space, request.ChangeId, cancellation);
        await copies.Retire(space, request.ChangeId, request.KeepAs, cancellation);
        await copies.Delete(space, request.ChangeId, cancellation);
        await engine.Forget(request.ChangeId, cancellation);

        if (request.LineId is { } line)
        {
            await space.Machine.Shell("for repository in \"$1\"/repos/*.git; do [ -d \"$repository\" ] && git --git-dir=\"$repository\" update-ref -d \"refs/heads/lines/$2\" 2>/dev/null; done; true", [space.Root, line.AsId()], cancellation);
        }
    }

    private async Task DeleteRepository(DeleteRepository request, CancellationToken cancellation)
    {
        await queue.Cancel(job => job.Suite.Id == request.Suite.Id && (job.Work?.Product.ProductId ?? job.Script?.ProductId) == request.ProductId, cancellation);
        SuiteSpace space = await Open(request.Suite, cancellation);

        foreach (string change in await copies.DeleteProduct(space, request.ProductId, cancellation))
        {
            await sandbox.Remove(space, change, cancellation);
            await engine.Forget(change, cancellation);
        }

        await sandbox.RemoveProduct(space, request.ProductId, cancellation);
        sources.Forget(request.Suite.Id, request.ProductId);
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
        sources.Forget(request.Suite.Id);
    }
}
