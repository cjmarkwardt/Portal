namespace Markwardt.Portal.Dev;

/// <summary>Requests about products and lines.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="lines">The line rules.</param>
/// <param name="views">The views.</param>
/// <param name="releases">The releases.</param>
/// <param name="deployments">Deploys releases.</param>
/// <param name="outbox">The requests to the worker.</param>
/// <param name="worker">The worker.</param>
/// <param name="time">The clock.</param>
/// <param name="urlIds">The URL IDs.</param>
/// <param name="addresses">The readable addresses.</param>
/// <param name="maker">Adds products.</param>
/// <param name="names">The names and folders.</param>
/// <param name="imports">Imports products.</param>
/// <param name="agentViews">What is shown of agents.</param>
/// <param name="folders">Checks for room.</param>
/// <param name="notifier">Takes back what was told of a deleted product's changes.</param>
/// <param name="chats">The side chats.</param>
/// <param name="journals">The journals.</param>
/// <param name="chatViews">What is shown of chats.</param>
/// <param name="rolling">The lines nobody chooses.</param>
/// <param name="cycles">The missions.</param>
internal sealed class ProductHandlers(IStore store, IGuard guard, IAccess access, ILineRules lines, IViews views, IReleases releases, IDeployments deployments, IOutbox outbox, IWorkerClient worker, TimeProvider time, IUrlIds urlIds, IAddresses addresses, IProductMaker maker, IProductNames names, IImports imports, IAgentViews agentViews, ISuiteFolders folders, INotifier notifier, ISideChats chats, IJournals journals, IChatViews chatViews, IRollingLines rolling, ICycles cycles) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Add<CreateProduct, IdResult>(async (request, caller, cancellation) => new IdResult { Id = await maker.Make(request, caller, cancellation) });
        rpc.Do<CancelProductImport>(CancelImport);
        rpc.Add<RetryProductImport, Done>(RetryImport);
        rpc.Run<GetProduct, ProductView>((request, caller) => Page(request.ProductId, caller));
        rpc.Do<SetProductState>(SetState);
        rpc.Run<SetProductUrlId, TextResult>(SetUrlId);
        rpc.Do<SetProductName>(Rename);
        rpc.Do<DeleteProduct>(Delete);
        rpc.Do<SetProductAccess>(SetAccess);
        rpc.Add<CreateLine, IdResult>(CreateLine);
        rpc.Run<GetLine, LineView>(Line);
        rpc.Do<SetLineState>(SetState);
        rpc.Do<SetMajorState>(SetState);
        rpc.Do<SetLineUses>(Uses);
        rpc.Run<SuggestLines, LineList>(Suggest);
    }

    private TextResult SetUrlId(SetProductUrlId request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        guard.Require(suite, caller, PermissionKeys.CreateProducts);
        RequireOwn(suite, product);
        product.UrlId = urlIds.Choose(request.UrlId, product.UrlId, value => IsTaken(suite, value, product.Id));
        return new() { Text = addresses.Product(suite, product) };
    }

    private void Rename(SetProductName request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        guard.Require(suite, caller, PermissionKeys.CreateProducts);
        RequireOwn(suite, product);
        string name = names.Check(suite, request.Name, product.Id);

        // Written down first: from before names could change, the name is all that says which folder is its.
        product.Folder = product.FolderName;
        product.Name = name;
    }

    // What the one product of a single product suite has in common with it is changed on the suite.
    private void RequireOwn(SuiteState suite, ProductData product)
    {
        if (suite.Sole?.Id == product.Id)
        {
            throw new DevException("This is the suite's: change it in the suite's settings.");
        }
    }

    // A product being imported holds its URL ID already.
    private bool IsTaken(SuiteState suite, string urlId, string? productId)
        => suite.Products.Any(product => product.Id != productId && (product.UrlId == urlId || product.Id == urlId)) || suite.Imports.Any(import => import.Product.UrlId == urlId || import.Id == urlId);

    private void CancelImport(CancelProductImport request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        guard.Require(suite, caller, PermissionKeys.CreateProducts);
        imports.Cancel(suite, suite.Imports.Find(request.ProductId) ?? throw DevException.Missing("The import"), caller.Id);
    }

    private async Task<Done> RetryImport(RetryProductImport request, Caller caller, CancellationToken cancellation = default)
    {
        SuiteState Retrying()
        {
            SuiteState suite = guard.Suite(request.SuiteId, caller);
            guard.Require(suite, caller, PermissionKeys.CreateProducts);
            guard.Active(suite);
            return suite;
        }

        // Permission first, so that only those who may add products learn of the room.
        await store.Run(() => _ = Retrying(), cancellation);
        await folders.CheckRoom(DataGroups.Repositories, request.SuiteId, cancellation);
        await store.Run(
            () =>
            {
                SuiteState suite = Retrying();
                ImportData import = suite.Imports.Find(request.ProductId) ?? throw DevException.Missing("The import");
                maker.Check(import.Product.Kind, string.Empty, request.Import);
                imports.Retry(suite, import, request.Import, caller.Require().Id);
            },
            cancellation);
        return new();
    }

    private ProductView Page(string productId, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(productId, caller);
        bool Has(string key)
            => access.Has(suite.Data, caller.Id, key, product);
        // Attempts at releases, unlike what came out, are for those who take part.
        bool takesPart = Has(PermissionKeys.Report);
        bool managesSecrets = Has(PermissionKeys.ManageSecrets);
        return new()
        {
            Id = product.Id,
            SuiteId = suite.Id,
            Name = product.Name,
            Address = addresses.Product(suite, product),
            UrlId = product.UrlId,
            CanSetUrlId = access.Has(suite.Data, caller.Id, PermissionKeys.CreateProducts),
            IsSingle = suite.Data.IsSingle,
            Folder = Has(PermissionKeys.SeeFiles) ? product.FolderName : null,
            Kind = product.Kind,
            State = product.State,
            HasUnreadAnswer = chatViews.HasUnread(suite, product, rolling.Only(suite, product), caller),
            Can = access.Can(suite.Data, caller.Id, product),
            Visibility = product.Visibility,
            Source = product.Source,
            SuiteVisibility = suite.Data.Visibility,
            SuiteSource = suite.Data.Source,
            ReportLimit = product.ReportLimit,
            CommentLimit = product.CommentLimit,
            CompactDays = product.CompactDays,
            SuiteReportLimit = suite.Data.ReportLimit,
            SuiteCommentLimit = suite.Data.CommentLimit,
            SuiteCompactDays = suite.Data.CompactDays,
            IsMember = access.IsMember(suite.Data, caller.Id),
            Lines = views.Lines(suite, product.Id),
            Unfinished = !Has(PermissionKeys.SeeChanges) ? [] : [.. suite.Changes.Peek()
                .Where(change => change.ProductId == product.Id && change.LineId is not null && change.State is not (ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled))
                .GroupBy(change => (LineId: change.LineId!, change.State))
                .Select(group => new LineCount { LineId = group.Key.LineId, State = group.Key.State, Count = group.Count() })],
            Releases = [.. suite.Releases.Peek().Where(release => release.ProductId == product.Id && (takesPart || (release.IsPublished && access.SeesReleases(suite.Data, caller.Id, product))))
                .OrderByDescending(release => release.Time).Select(release => views.Release(suite, release))],
            HasNoAgent = suite.Data.IsSingle && Has(PermissionKeys.RunAi) && !access.Has(suite.Data, caller.Id, PermissionKeys.ManageAgents) && agentViews.Open(suite).Count == 0,
            Tokens = !Has(PermissionKeys.ManageReleases) ? [] : [.. product.Tokens.Select(token => new DownloadToken { Id = token.Id, Name = token.Name, Created = token.Created })],
            Secrets = !managesSecrets ? [] : [.. product.Secrets.Select(secret => new SecretInfo { Id = secret.Id, Name = secret.Name, IsMissing = secret.Value.Length == 0 })],
            ApiUrl = $"{caller.AppUrl.TrimEnd('/')}/{DevRoutes.Releases}{suite.Id}/{product.Id}",
            NextMajor = suite.Lines.Where(line => line.ProductId == product.Id).Select(line => line.Major ?? 0).DefaultIfEmpty(0).Max() + 1,
        };
    }

    private bool Uses(SuiteState suite, ProductData user, ProductData used)
        => suite.Lines.Where(line => line.ProductId == user.Id).Any(line => line.Uses.Any(id => suite.Lines.Find(id)?.ProductId == used.Id));

    // What a retired line used is no longer in use.
    private bool UsesNow(SuiteState suite, ProductData user, ProductData used)
        => suite.Lines.Where(line => line.ProductId == user.Id && line.State == LifeState.Active).Any(line => line.Uses.Any(id => suite.Lines.Find(id)?.ProductId == used.Id));

    // What a line uses that is retired, itself or its product, if anything is.
    private LineData? RetiredUse(SuiteState suite, LineData line)
        => line.Uses.Select(suite.Lines.Find).OfType<LineData>()
            .FirstOrDefault(used => used.State == LifeState.Retired || suite.Products.Find(used.ProductId)!.State == LifeState.Retired);

    private void SetState(SetLineState request, Caller caller)
    {
        (SuiteState suite, ProductData product, LineData line) = guard.Line(request.LineId, caller);
        RequireRetiring(suite, product, caller);
        SetState(suite, product, line, request.State);
    }

    // A refusal of any one line undoes the others, so a major line is never left half retired.
    private void SetState(SetMajorState request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        RequireRetiring(suite, product, caller);
        foreach (LineData line in suite.Lines.Where(line => line.ProductId == product.Id && line.Major == request.Major).ToList())
        {
            SetState(suite, product, line, request.State);
        }
    }

    private void RequireRetiring(SuiteState suite, ProductData product, Caller caller)
    {
        guard.Require(suite, caller, PermissionKeys.ManageLines, product);
        guard.Active(suite, product);
        if (product.Kind != ProductKind.Maintained)
        {
            throw new DevException("A rolling product is retired as a whole.");
        }
    }

    private void SetState(SuiteState suite, ProductData product, LineData line, LifeState state)
    {
        if (state == line.State)
        {
            return;
        }

        if (state == LifeState.Active)
        {
            if (RetiredUse(suite, line) is { } needed)
            {
                throw new DevException($"Restore {Named(suite, needed)} first, which it uses.");
            }

            line.State = LifeState.Active;
            return;
        }

        if (suite.Lines.FirstOrDefault(other => other.State == LifeState.Active && other.Uses.Contains(line.Id)
            && suite.Products.Find(other.ProductId)!.State == LifeState.Active) is { } user)
        {
            throw new DevException($"{Named(suite, user)} uses it.");
        }

        if (suite.Changes.Any(change => change.LineId == line.Id && (change.State == ChangeState.Merging || suite.Jobs.Find(change.JobId) is not null))
            || suite.Releases.Any(release => release.LineId == line.Id && releases.IsUnderway(release)))
        {
            throw new DevException("Wait until no AI work, merge or release of it is under way.");
        }

        line.State = LifeState.Retired;
    }

    private bool IsBusy(SuiteState suite, ProductData product)
        => suite.Changes.Any(change => change.ProductId == product.Id
                && (change.State == ChangeState.Merging || suite.Jobs.Find(change.JobId) is not null))
            || suite.Releases.Any(release => release.ProductId == product.Id && releases.IsUnderway(release));

    private void SetState(SetProductState request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        guard.Require(suite, caller, PermissionKeys.RetireProducts, product);
        guard.Active(suite);
        if (request.State == product.State)
        {
            return;
        }

        if (request.State == LifeState.Active)
        {
            if (suite.Products.FirstOrDefault(other => other.State == LifeState.Retired && other.Id != product.Id && UsesNow(suite, product, other)) is { } needed)
            {
                throw new DevException($"Restore {needed.Name} first, which it uses.");
            }

            // A single product suite shows one product, so with another back it is one no longer.
            suite.Data.IsSingle = false;
            product.State = LifeState.Active;
            return;
        }

        if (suite.Sole?.Id == product.Id)
        {
            throw new DevException("Retire the suite instead.");
        }

        if (suite.Products.FirstOrDefault(other => other.State == LifeState.Active && other.Id != product.Id && UsesNow(suite, other, product)) is { } user)
        {
            throw new DevException($"{user.Name} uses it.");
        }

        if (IsBusy(suite, product))
        {
            throw new DevException("Wait until no AI work, merge or release of it is under way.");
        }

        List<ReleaseData> own = [.. suite.Releases.Where(release => release.ProductId == product.Id && release.IsPublished && !release.IsRetired)];
        if (suite.Releases.FirstOrDefault(other => other.ProductId != product.Id && other.IsPublished && !other.IsRetired
            && own.Any(release => other.BuiltAgainst.Contains(release.Id))) is { } built)
        {
            throw new DevException($"{suite.Products.Find(built.ProductId)!.Name} {built.Version} was built against it, so retire that release first.");
        }

        foreach (ReleaseData release in own)
        {
            deployments.Drop(suite, release);
            release.IsRetired = true;
            release.Files = [];
            Forget(releases.Folder(suite, release.Id));
        }

        product.State = LifeState.Retired;
    }

    private void Forget(string folder)
        => store.Defer(_ =>
        {
            Paths.Delete(folder);
            return Task.CompletedTask;
        });

    private void Delete(DeleteProduct request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        guard.Require(suite, caller, PermissionKeys.DeleteProducts, product);
        if (product.State != LifeState.Retired)
        {
            throw new DevException("Retire it first.");
        }

        if (suite.Products.FirstOrDefault(other => other.Id != product.Id && Uses(suite, other, product)) is { } user)
        {
            throw new DevException($"{user.Name} uses it.");
        }

        foreach (ChangeData change in suite.Changes.Where(change => change.ProductId == product.Id).ToList())
        {
            notifier.Withdraw($"change:{change.Id}");
            chats.DeleteAll(suite, change.Id);
            journals.Leave(suite, change);
            suite.Changes.Remove(change.Id);
        }

        notifier.Withdraw($"reports:{product.Id}");

        foreach (ChangeData change in suite.Changes)
        {
            change.Dependencies.RemoveAll(dependency => suite.Changes.Find(dependency.ChangeId) is null);
        }

        foreach (ReleaseData release in suite.Releases.Where(release => release.ProductId == product.Id).ToList())
        {
            deployments.Drop(suite, release);
            suite.Releases.Remove(release.Id);
            Forget(releases.Folder(suite, release.Id));
        }

        foreach (RunData run in suite.Runs.Where(run => run.ProductId == product.Id).ToList())
        {
            suite.Runs.Remove(run.Id);
        }

        foreach (CycleData cycle in product.Cycles.ToList())
        {
            cycles.Remove(suite, product, cycle);
        }

        chats.DeleteLines(suite, product.Id);
        foreach (LineData line in suite.Lines.Where(line => line.ProductId == product.Id).ToList())
        {
            suite.Lines.Remove(line.Id);
        }

        journals.Delete(suite, product.Id);

        foreach (MemberData member in suite.Data.Members.Values)
        {
            member.ProductRoles.Remove(product.Id);
        }

        suite.Data.Labels.RemoveAll(label => label.ProductId == product.Id);
        suite.Products.Remove(product.Id);
        outbox.Add(new DeleteRepository { Suite = suite.Ref, ProductId = product.Id });
    }

    private void SetAccess(SetProductAccess request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        guard.Require(suite, caller, PermissionKeys.ProductAccess, product);
        guard.Active(suite);
        RequireOwn(suite, product);
        if ((request.Visibility is { } visibility && !Enum.IsDefined(visibility)) || (request.Source is { } source && !Enum.IsDefined(source)))
        {
            throw new DevException("Choose who sees it and who gets its source.");
        }

        if (request.ReportLimit is < -1 or > 10_000 || request.CommentLimit is < -1 or > 10_000 || request.CompactDays is < 0 or > 3650)
        {
            throw new DevException("A limit is up to 10000 a day, and compacting takes up to 3650 days.");
        }

        product.Visibility = request.Visibility;
        product.Source = request.Source;
        if (product.Source == Source.Everyone && access.VisibilityOf(suite.Data, product) == Visibility.Private)
        {
            product.Source = Source.Members;
        }

        lines.Check(suite);
        product.ReportLimit = request.ReportLimit;
        product.CommentLimit = request.CommentLimit;
        product.CompactDays = request.CompactDays;
    }

    private (SuiteState Suite, ProductData Product, LineData From, int Major, int Minor) Branching(CreateLine request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        guard.Require(suite, caller, PermissionKeys.ManageLines, product);
        guard.Active(suite, product);
        if (product.Kind != ProductKind.Maintained)
        {
            throw new DevException("A rolling product has one line.");
        }

        List<LineData> own = [.. suite.Lines.Where(line => line.ProductId == product.Id).OrderByDescending(line => line.Major).ThenByDescending(line => line.Minor)];
        LineData from = request.Major is null ? own[0] : own.FirstOrDefault(line => line.Major == request.Major) ?? throw DevException.Missing("The major line");
        if (RetiredUse(suite, from) is { } needed)
        {
            throw new DevException($"Restore {Named(suite, needed)} first, which the new line would use.");
        }

        if (request.Major is null)
        {
            return (suite, product, from, from.Major!.Value + 1, 0);
        }

        return (suite, product, from, from.Major!.Value, from.Minor!.Value + 1);
    }

    private async Task<IdResult> CreateLine(CreateLine request, Caller caller, CancellationToken cancellation = default)
    {
        string lineId = Ids.New();
        CreateBranch branch = await store.Run(
            () =>
            {
                (SuiteState suite, ProductData product, LineData from, _, _) = Branching(request, caller);
                return new CreateBranch { Suite = suite.Ref, ProductId = product.Id, LineId = lineId, FromLineId = from.Id };
            },
            cancellation);
        await worker.Send(branch, cancellation);
        await store.Run(
            () =>
            {
                (SuiteState suite, ProductData product, LineData from, int major, int minor) = Branching(request, caller);
                if (from.Id != branch.FromLineId)
                {
                    throw new DevException("Another line was made at the same time. Try again.");
                }

                // A new line starts by using what the line it was made from uses.
                suite.Lines.Add(new() { Id = lineId, ProductId = product.Id, Major = major, Minor = minor, FromLineId = from.Id, Uses = [.. from.Uses], Created = time.GetUtcNow() });
                lines.Check(suite);
            },
            cancellation);
        return new() { Id = lineId };
    }

    private string Named(SuiteState suite, LineData line)
    {
        UsedLine named = Used(suite, line);
        return named.LineName == named.ProductName ? named.ProductName : $"{named.ProductName} {named.LineName}";
    }

    private UsedLine Used(SuiteState suite, LineData line)
    {
        ProductData product = suite.Products.Find(line.ProductId)!;
        return new() { ProductId = product.Id, ProductName = product.Name, LineId = line.Id, LineName = views.Line(suite, line).Name, Address = addresses.Line(suite, line) };
    }

    private LineView Line(GetLine request, Caller caller)
    {
        (SuiteState suite, ProductData product, LineData line) = guard.Line(request.LineId, caller);
        bool seesChanges = access.Has(suite.Data, caller.Id, PermissionKeys.SeeChanges, product);
        List<ChangeData> changes = !seesChanges ? [] : [.. suite.Changes.Peek().Where(change => change.ProductId == product.Id)];
        List<ChangeData> own = [.. changes.Where(change => change.LineId == line.Id).OrderByDescending(change => change.Updated)];
        IReadOnlyList<ChangeSummary> In(params ChangeState[] states)
            => [.. own.Where(change => states.Contains(change.State)).Select(change => views.Change(suite, change, caller))];
        return new()
        {
            Line = views.Line(suite, line),
            ProductName = product.Name,
            Kind = product.Kind,
            State = product.State == LifeState.Retired ? product.State : line.State,
            HasUnreadAnswer = chatViews.HasUnread(suite, product, line.Id, caller),
            Can = access.Can(suite.Data, caller.Id, product),
            Changes = new()
            {
                Reports = In(ChangeState.Report),
                Open = In(ChangeState.Open),
                InProgress = In(ChangeState.Working, ChangeState.Paused, ChangeState.Failed),
                Ready = In(ChangeState.Ready),
                Complete = In(ChangeState.Complete, ChangeState.Merging),
                Unreleased = In(ChangeState.Merged),
            },
            Releases = [.. suite.Releases.Peek().Where(release => release.LineId == line.Id && (access.Has(suite.Data, caller.Id, PermissionKeys.Report, product) || (release.IsPublished && access.SeesReleases(suite.Data, caller.Id, product))))
                .OrderByDescending(release => release.Time).Select(release => views.Release(suite, release))],
            Uses = [.. line.Uses.Select(suite.Lines.Find).OfType<LineData>()
                .Where(used => access.Sees(suite.Data, caller.Id, suite.Products.Find(used.ProductId)!))
                .Select(used => Used(suite, used))],
            CanUse = !access.Has(suite.Data, caller.Id, PermissionKeys.ManageLines, product) ? [] : [.. suite.Lines
                .Where(other => other.ProductId != product.Id && other.State == LifeState.Active && suite.Products.Find(other.ProductId) is { State: LifeState.Active } used
                    && access.Sees(suite.Data, caller.Id, used) && lines.Closure(suite, other).All(further => further.ProductId != product.Id))
                .OrderBy(other => suite.Products.Find(other.ProductId)!.Name).ThenByDescending(other => other.Major).ThenByDescending(other => other.Minor)
                .Select(other => Used(suite, other))],
        };
    }

    private void Uses(SetLineUses request, Caller caller)
    {
        (SuiteState suite, ProductData product, LineData line) = guard.Line(request.LineId, caller);
        guard.Require(suite, caller, PermissionKeys.ManageLines, product);
        guard.Active(suite, product, line);
        foreach (string id in request.UsedLineIds)
        {
            LineData used = suite.Lines.Find(id) ?? throw DevException.Missing("A line");
            ProductData other = suite.Products.Find(used.ProductId)!;
            if (!line.Uses.Contains(id))
            {
                if (!access.Sees(suite.Data, caller.Id, other))
                {
                    throw DevException.Missing("A line");
                }

                guard.Active(suite, other, used);
            }

            if (other.Id == product.Id)
            {
                throw new DevException("A product does not use itself.");
            }
        }

        // What the caller is not shown is not theirs to take away.
        IEnumerable<string> unseen = line.Uses.Where(id => suite.Lines.Find(id) is { } used && !access.Sees(suite.Data, caller.Id, suite.Products.Find(used.ProductId)!));
        line.Uses = [.. unseen.Concat(request.UsedLineIds).Distinct()];
        lines.Check(suite);
    }

    private LineList Suggest(SuggestLines request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        string[] parts = request.Version.Split('.');
        IEnumerable<LineData> own = suite.Lines.Where(line => line.ProductId == product.Id && line.State == LifeState.Active);
        if (product.Kind == ProductKind.Maintained && parts.Length >= 2 && int.TryParse(parts[0], out int major) && int.TryParse(parts[1], out int minor))
        {
            own = own.Where(line => line.Major > major || (line.Major == major && line.Minor >= minor));
        }

        return new() { Lines = [.. own.OrderBy(line => line.Major).ThenBy(line => line.Minor).Select(line => views.Line(suite, line))] };
    }
}
