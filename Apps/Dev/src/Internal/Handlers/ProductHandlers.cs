namespace Markwardt.Portal.Dev;

/// <summary>Requests about products, lines and change cycles.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="lines">The line rules.</param>
/// <param name="briefs">The engines.</param>
/// <param name="views">The views.</param>
/// <param name="releases">The releases.</param>
/// <param name="actions">The actions.</param>
/// <param name="outbox">The requests to the worker.</param>
/// <param name="worker">The worker.</param>
/// <param name="time">The clock.</param>
/// <param name="urlIds">The URL IDs.</param>
/// <param name="addresses">The readable addresses.</param>
internal sealed class ProductHandlers(IStore store, IGuard guard, IAccess access, ILineRules lines, IBriefs briefs, IViews views, IReleases releases, IActions actions, IOutbox outbox, IWorkerClient worker, TimeProvider time, IUrlIds urlIds, IAddresses addresses) : IHandlers
{
    private readonly Regex productName = new(@"^[A-Za-z0-9](?:[A-Za-z0-9 ._-]{0,38}[A-Za-z0-9_-])?\z");

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Add<CreateProduct, IdResult>(Create);
        rpc.Run<GetProduct, ProductView>((request, caller) => Page(request.ProductId, caller));
        rpc.Do<SetProductState>(SetState);
        rpc.Run<SetProductUrlId, TextResult>(SetUrlId);
        rpc.Do<DeleteProduct>(Delete);
        rpc.Do<SaveProductDefaults>(Defaults);
        rpc.Do<SetProductAccess>(SetAccess);
        rpc.Add<CreateLine, IdResult>(CreateLine);
        rpc.Run<GetLine, LineView>(Line);
        rpc.Do<SetLineState>(SetState);
        rpc.Do<SetLineUses>(Uses);
        rpc.Run<SuggestLines, LineList>(Suggest);
        rpc.Run<SaveCycle, IdResult>(SaveCycle);
        rpc.Do<PauseCycle>(Pause);
        rpc.Do<RemoveCycle>((request, caller) =>
        {
            (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
            guard.Require(suite, caller, PermissionKeys.RunAi, product);
            if (product.Cycles.RemoveAll(cycle => cycle.Id == request.CycleId) == 0)
            {
                throw DevException.Missing("The cycle");
            }
        });
    }

    private SuiteState Creating(CreateProduct request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        guard.Require(suite, caller, PermissionKeys.CreateProducts);
        guard.Active(suite);
        if (!productName.IsMatch(request.Name.Trim()) || suite.Products.Any(product => product.Name.Equals(request.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new DevException("A product needs a name of its own, of up to 40 letters, digits, spaces, dots, hyphens and underscores, as it names a folder.");
        }

        // Refused now, before a repository is made for it.
        UrlId(suite, request);

        return suite;
    }

    private string UrlId(SuiteState suite, CreateProduct request)
        => urlIds.Choose(request.UrlId, string.Empty, value => suite.Products.Any(product => product.UrlId == value));

    private TextResult SetUrlId(SetProductUrlId request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        guard.Require(suite, caller, PermissionKeys.CreateProducts);
        product.UrlId = urlIds.Choose(request.UrlId, product.UrlId, value => suite.Products.Any(other => other.Id != product.Id && other.UrlId == value));
        return new() { Text = addresses.Product(suite, product) };
    }

    private async Task<IdResult> Create(CreateProduct request, Caller caller, CancellationToken cancellation = default)
    {
        SuiteRef reference = await store.Run(() => Creating(request, caller).Ref, cancellation);
        string productId = Ids.New();
        string lineId = Ids.New();
        await worker.Send(new CreateRepository { Suite = reference, ProductId = productId, LineId = lineId }, cancellation);
        await store.Run(
            () =>
            {
                SuiteState suite = Creating(request, caller);
                suite.Products.Add(new() { Id = productId, Name = request.Name.Trim(), Kind = request.Kind, UrlId = UrlId(suite, request) });
                LineData line = new() { Id = lineId, ProductId = productId, Created = time.GetUtcNow() };
                if (request.Kind == ProductKind.Maintained)
                {
                    // Major 0 starts at minor 1, so that its first release is 0.1.0.
                    line.Major = 0;
                    line.Minor = 1;
                }

                suite.Lines.Add(line);
                foreach (InstructionData instruction in suite.Data.Instructions.Where(instruction => !instruction.DefaultOn))
                {
                    instruction.OffLineIds.Add(lineId);
                }
            },
            cancellation);
        return new() { Id = productId };
    }

    private ProductView Page(string productId, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(productId, caller);
        bool Has(string key)
            => access.Has(suite.Data, caller.Id, key, product);
        bool changes = Has(PermissionKeys.SeeChanges);
        bool managesSecrets = Has(PermissionKeys.ManageSecrets);
        return new()
        {
            Id = product.Id,
            SuiteId = suite.Id,
            Name = product.Name,
            Address = addresses.Product(suite, product),
            UrlId = product.UrlId,
            CanSetUrlId = access.Has(suite.Data, caller.Id, PermissionKeys.CreateProducts),
            Kind = product.Kind,
            State = product.State,
            Can = access.Can(suite.Data, caller.Id, product),
            SourceRole = product.SourceRole,
            IsPublic = product.IsPublic,
            SuiteSourceRole = suite.Data.SourceRole,
            SuiteIsPublic = suite.Data.IsPublic,
            Lines = views.Lines(suite, product.Id),
            Releases = [.. suite.Releases.Where(release => release.ProductId == product.Id && (changes || (release.IsPublished && access.SeesReleases(suite.Data, caller.Id, product))))
                .OrderByDescending(release => release.Time).Select(release => views.Release(suite, release))],
            Cycles = !changes ? [] : [.. product.Cycles.Select(cycle => new CycleInfo
            {
                Id = cycle.Id,
                ProductId = product.Id,
                LineId = cycle.LineId,
                Name = cycle.Name,
                Text = cycle.Text,
                IntervalMinutes = cycle.IntervalMinutes,
                MaxRuns = cycle.MaxRuns,
                Runs = cycle.Runs,
                AutoComplete = cycle.AutoComplete,
                AutoMerge = cycle.AutoMerge,
                IsPaused = cycle.IsPaused,
                Problem = cycle.Problem,
            })],
            DefaultEngineId = product.DefaultEngineId,
            Tokens = !Has(PermissionKeys.ManageReleases) ? [] : [.. product.Tokens.Select(token => new DownloadToken { Id = token.Id, Name = token.Name, Created = token.Created })],
            Secrets = !managesSecrets ? [] : [.. product.Secrets.Select(secret => new SecretInfo { Id = secret.Id, Name = secret.Name, Actions = [.. secret.Actions] })],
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
        guard.Require(suite, caller, PermissionKeys.ManageLines, product);
        guard.Active(suite, product);
        if (product.Kind != ProductKind.Maintained)
        {
            throw new DevException("A rolling product is retired as a whole.");
        }

        if (request.State == line.State)
        {
            return;
        }

        if (request.State == LifeState.Active)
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
            || suite.Releases.Any(release => release.LineId == line.Id && release.JobId is not null)
            || suite.Runs.Any(run => run.LineId == line.Id && run.State is RunState.Waiting or RunState.Running && run.IsRemote))
        {
            throw new DevException("Wait until no AI work, merge or release of it is under way.");
        }

        line.State = LifeState.Retired;
    }

    private bool IsBusy(SuiteState suite, ProductData product)
        => suite.Changes.Any(change => change.ProductId == product.Id
                && (change.State == ChangeState.Merging || suite.Jobs.Find(change.JobId) is not null))
            || suite.Releases.Any(release => release.ProductId == product.Id && release.JobId is not null)
            || suite.Runs.Any(run => run.ProductId == product.Id && run.State is RunState.Waiting or RunState.Running && run.IsRemote);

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

            product.State = LifeState.Active;
            return;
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
            foreach (NotificationData notification in store.Global.Notifications.Where(item => item.Url == $"changes/{change.Id}").ToList())
            {
                store.Global.Notifications.Remove(notification.Id);
            }

            suite.Changes.Remove(change.Id);
        }

        foreach (ReleaseData release in suite.Releases.Where(release => release.ProductId == product.Id).ToList())
        {
            suite.Releases.Remove(release.Id);
            Forget(releases.Folder(suite, release.Id));
        }

        foreach (RunData run in suite.Runs.Where(run => run.ProductId == product.Id).ToList())
        {
            suite.Runs.Remove(run.Id);
            Forget(actions.Folder(suite, run.Id));
        }

        foreach (LineData line in suite.Lines.Where(line => line.ProductId == product.Id).ToList())
        {
            suite.Lines.Remove(line.Id);
            suite.Data.Instructions.ForEach(instruction => instruction.OffLineIds.Remove(line.Id));
        }

        foreach (MemberData member in suite.Data.Members.Values)
        {
            member.ProductRoles.Remove(product.Id);
        }

        suite.Data.Instructions.ForEach(instruction => instruction.MajorRules.RemoveAll(rule => rule.ProductId == product.Id));
        suite.Data.Labels.RemoveAll(label => label.ProductId == product.Id);
        suite.Products.Remove(product.Id);
        outbox.Add(new DeleteRepository { Suite = suite.Ref, ProductId = product.Id });
    }

    private void SetAccess(SetProductAccess request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        guard.Require(suite, caller, PermissionKeys.ProductAccess, product);
        guard.Active(suite);
        if (request.SourceRole is { } role && !Enum.IsDefined(role))
        {
            throw new DevException("Choose who gets the source.");
        }

        product.SourceRole = request.SourceRole;
        product.IsPublic = request.IsPublic;
        lines.Check(suite);
    }

    private void Defaults(SaveProductDefaults request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        guard.Require(suite, caller, PermissionKeys.ManageEngines, product);
        if (request.EngineId is { } id && !suite.Data.Engines.Any(engine => engine.Id == id && !engine.IsLocal))
        {
            throw new DevException("A default engine is one of the server's.");
        }

        product.DefaultEngineId = request.EngineId;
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
                foreach (InstructionData instruction in suite.Data.Instructions)
                {
                    bool on = instruction.MajorRules.FirstOrDefault(rule => rule.ProductId == product.Id && rule.Major == major)?.On ?? instruction.DefaultOn;
                    if (!on)
                    {
                        instruction.OffLineIds.Add(lineId);
                    }
                }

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
        List<ChangeData> changes = !seesChanges ? [] : [.. suite.Changes.Where(change => change.ProductId == product.Id)];
        List<ChangeData> own = [.. changes.Where(change => change.LineId == line.Id).OrderByDescending(change => change.Updated)];
        IReadOnlyList<ChangeSummary> In(params ChangeState[] states)
            => [.. own.Where(change => states.Contains(change.State)).Select(change => views.Change(suite, change, caller))];
        List<LineData> table = product.Kind != ProductKind.Maintained || !seesChanges ? []
            : [.. suite.Lines.Where(other => other.ProductId == product.Id).OrderBy(other => other.Major).ThenBy(other => other.Minor)];
        return new()
        {
            Line = views.Line(suite, line),
            ProductName = product.Name,
            Kind = product.Kind,
            State = product.State == LifeState.Retired ? product.State : line.State,
            Can = access.Can(suite.Data, caller.Id, product),
            Changes = new()
            {
                Open = In(ChangeState.Open),
                InProgress = In(ChangeState.Working, ChangeState.Paused, ChangeState.Failed),
                Ready = In(ChangeState.Ready),
                Complete = In(ChangeState.Complete, ChangeState.Merging),
                Unreleased = In(ChangeState.Merged),
            },
            Releases = [.. suite.Releases.Where(release => release.LineId == line.Id && (seesChanges || (release.IsPublished && access.SeesReleases(suite.Data, caller.Id, product))))
                .OrderByDescending(release => release.Time).Select(release => views.Release(suite, release))],
            Uses = [.. line.Uses.Select(suite.Lines.Find).OfType<LineData>()
                .Where(used => access.Sees(suite.Data, caller.Id, suite.Products.Find(used.ProductId)!))
                .Select(used => Used(suite, used))],
            CanUse = !access.Has(suite.Data, caller.Id, PermissionKeys.ManageLines, product) ? [] : [.. suite.Lines
                .Where(other => other.ProductId != product.Id && other.State == LifeState.Active && suite.Products.Find(other.ProductId) is { State: LifeState.Active } used
                    && access.Sees(suite.Data, caller.Id, used) && lines.Closure(suite, other).All(further => further.ProductId != product.Id))
                .OrderBy(other => suite.Products.Find(other.ProductId)!.Name).ThenByDescending(other => other.Major).ThenByDescending(other => other.Minor)
                .Select(other => Used(suite, other))],
            TableLines = [.. table.Select(other => views.Line(suite, other))],
            Table = table.Count == 0 ? [] : [.. changes.Where(change => change.State != ChangeState.Cancelled && change.LineId is not null)
                .GroupBy(change => change.OriginalId ?? change.Id)
                .Select(family => (Original: family.OrderBy(change => change.Number).First(), Members: family.ToList()))
                .OrderByDescending(family => family.Original.Number)
                .Select(family => new LinesTableRow
                {
                    Title = family.Original.Title,
                    ChangeId = family.Original.Id,
                    Address = addresses.Change(suite, family.Original),
                    Cells = [.. table.Select(column => Cell(suite, family.Members, column))],
                })],
        };
    }

    private HistoryMode Cell(SuiteState suite, IReadOnlyList<ChangeData> family, LineData line)
    {
        if (family.FirstOrDefault(change => change.LineId == line.Id) is { } own)
        {
            return own.State switch
            {
                ChangeState.Released => HistoryMode.Released,
                ChangeState.Merged => HistoryMode.Merged,
                _ => HistoryMode.Pending,
            };
        }

        // What merged on a line before another was made from it is in that other too.
        DateTimeOffset cutoff = line.Created;
        for (LineData? source = suite.Lines.Find(line.FromLineId); source is not null; source = suite.Lines.Find(source.FromLineId))
        {
            if (family.Any(change => change.LineId == source.Id && change.Merged <= cutoff))
            {
                return suite.Releases.Any(release => release.LineId == line.Id && release.IsPublished) ? HistoryMode.Released : HistoryMode.Merged;
            }

            cutoff = source.Created;
        }

        return HistoryMode.Absent;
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

    private IdResult SaveCycle(SaveCycle request, Caller caller)
    {
        CycleInfo info = request.Cycle;
        (SuiteState suite, ProductData product) = guard.Product(info.ProductId, caller);
        PortalUser user = caller.Require();
        guard.Require(suite, caller, PermissionKeys.RunAi, product);
        guard.Active(suite, product);
        if (suite.Lines.Find(info.LineId) is not { } target || target.ProductId != product.Id)
        {
            throw DevException.Missing("The line");
        }

        guard.Active(suite, product, target);

        if (string.IsNullOrWhiteSpace(info.Name) || string.IsNullOrWhiteSpace(info.Text) || info.IntervalMinutes < 1 || info.MaxRuns <= 0)
        {
            throw new DevException("A cycle needs a name, a prompt and at least a minute between changes.");
        }

        EngineData engine = briefs.DefaultEngine(suite, product) ?? throw new DevException("A cycle runs on the default engine, and there is none.");
        if (!access.MayUse(suite.Data, user.Id, engine, product))
        {
            throw DevException.Forbidden("A cycle runs on the default engine, which you may not use.");
        }

        CycleData? cycle = product.Cycles.FirstOrDefault(item => item.Id == info.Id);

        // Editing a cycle that merges by itself turns that off for someone who may not merge, so only turning it on is refused.
        if (info.AutoMerge && cycle?.AutoMerge != true)
        {
            guard.Require(suite, caller, PermissionKeys.Merge, product);
        }

        if (cycle is null)
        {
            if (info.Id.Length > 0)
            {
                throw DevException.Missing("The cycle");
            }

            cycle = new() { Id = Ids.New() };
            product.Cycles.Add(cycle);
        }

        cycle.LineId = info.LineId;
        cycle.Name = info.Name.Trim();
        cycle.Text = info.Text;
        cycle.IntervalMinutes = info.IntervalMinutes;
        cycle.MaxRuns = info.MaxRuns;
        cycle.AutoComplete = info.AutoComplete || info.AutoMerge;
        cycle.AutoMerge = info.AutoMerge && access.Has(suite.Data, user.Id, PermissionKeys.Merge, product);
        cycle.Problem = null;
        cycle.UserId = user.Id;
        return new() { Id = cycle.Id };
    }

    // Pausing is apart from editing, so that it leaves alone whose cycle it is and what it does.
    private void Pause(PauseCycle request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        guard.Require(suite, caller, PermissionKeys.RunAi, product);
        CycleData cycle = product.Cycles.FirstOrDefault(item => item.Id == request.CycleId) ?? throw DevException.Missing("The cycle");

        // Resuming sets off what the cycle does, which takes what setting that up takes.
        if (!request.IsPaused)
        {
            guard.Active(suite, product, suite.Lines.Find(cycle.LineId));
            EngineData engine = briefs.DefaultEngine(suite, product) ?? throw new DevException("A cycle runs on the default engine, and there is none.");
            if (!access.MayUse(suite.Data, caller.Require().Id, engine, product))
            {
                throw DevException.Forbidden("A cycle runs on the default engine, which you may not use.");
            }

            if (cycle.AutoMerge)
            {
                guard.Require(suite, caller, PermissionKeys.Merge, product);
            }
        }

        cycle.IsPaused = request.IsPaused;
    }
}
