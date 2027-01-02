namespace Markwardt.Portal.Dev;

/// <summary>Requests about suites: their pages, settings, life, labels and search.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="lines">The line rules.</param>
/// <param name="views">The views.</param>
/// <param name="releases">The releases.</param>
/// <param name="invites">The invite links.</param>
/// <param name="folders">The suite folders.</param>
/// <param name="backups">The backups.</param>
/// <param name="worker">The worker.</param>
/// <param name="urlIds">The URL IDs.</param>
/// <param name="addresses">The readable addresses.</param>
/// <param name="imports">The products being imported.</param>
/// <param name="names">The names of products.</param>
/// <param name="maker">Adds products.</param>
/// <param name="unfinished">Removes a suite left without its product.</param>
/// <param name="agentViews">Says what is missing for AI work.</param>
/// <param name="visits">Notes where accounts ask from.</param>
/// <param name="people">Who can sign in.</param>
/// <param name="notifier">Takes back what was told of a deleted suite.</param>
/// <param name="sizes">Measures what is beside a suite's disk.</param>
/// <param name="agents">Says who helps an agent.</param>
internal sealed class SuiteHandlers(IStore store, IGuard guard, IAccess access, ILineRules lines, IViews views, IReleases releases, IInvites invites, ISuiteFolders folders, IBackups backups, IWorkerClient worker, IUrlIds urlIds, IAddresses addresses, IImports imports, IProductNames names, IProductMaker maker, IUnfinishedSuites unfinished, IAgentViews agentViews, IVisits visits, IPeople people, INotifier notifier, IFolderSizes sizes, IAgents agents) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Add<ListSuites, SuiteList>(async (_, caller, cancellation) =>
        {
            await invites.Sync(cancellation);
            return await store.Run(() => List(caller), cancellation);
        });
        rpc.Add<GetSuite, SuiteView>(async (request, caller, cancellation) =>
        {
            await invites.Sync(cancellation);
            (SuiteView view, bool isWarned) = await store.Run(
                () =>
                {
                    SuiteView found = Page(request.SuiteId, caller);
                    return (found, caller.User is { } user && (user.IsAdmin || access.IsOwner(store.Suite(request.SuiteId)!.Data, user.Id)));
                },
                cancellation);
            return isWarned ? view with { BackupWarning = await backups.Warning(view.Id, cancellation) } : view;
        });
        rpc.Add<CreateSuite, IdResult>(Create);
        rpc.Do<SetSuiteState>(SetState);
        rpc.Run<SetSuiteUrlId, TextResult>(SetUrlId);
        rpc.Add<DeleteSuite, Done>(Delete);
        rpc.Run<GetSuiteSettings, SuiteSettings>(Settings);
        rpc.Do<SaveSuiteSettings>(SaveSettings);
        rpc.Do<SetSuiteTracked>(Track);
        rpc.Run<Search, SearchResults>(Search);
        rpc.Add<GetResources, ResourceUse>(async (request, caller, cancellation) =>
        {
            (SuiteRef suite, string? releaseFiles, string? attached) = await store.Run(
                () =>
                {
                    SuiteState found = Permitted(request.SuiteId, caller, PermissionKeys.Resources);
                    return (found.Ref, found.ReleaseRoot, found.AttachmentRoot);
                },
                cancellation);
            ResourceUse use = await worker.Send(new GetSuiteResources { Suite = suite }, cancellation);

            // What is on the computer beside the suite's disk is counted here.
            return use with
            {
                DiskParts =
                [
                    .. use.DiskParts,
                    .. await sizes.Measure(
                        request.SuiteId,
                        [
                            ("Releases", releaseFiles is null ? [] : [releaseFiles]),
                            ("Being Staged", [Path.Combine(suite.Location, "runner"), Path.Combine(suite.Location, "runs")]),
                            ("Attachments", attached is null ? [] : [attached]),
                        ],
                        cancellation),
                ],
            };
        });
    }

    private void RequireCreator(Caller caller)
    {
        if (!caller.Require().Can("create-suites"))
        {
            throw DevException.Forbidden("You may not create suites.");
        }
    }

    private bool IsOwnerless(SuiteState suite)
        => !suite.Data.Members.Any(member => member.Value.Role == Role.Owner && people.Find(member.Key) is not null);

    private SuiteState Permitted(string suiteId, Caller caller, string key)
    {
        SuiteState suite = guard.Suite(suiteId, caller);
        guard.Require(suite, caller, key);
        return suite;
    }

    // A portal admin also sees the suites they could make themselves an owner of.
    private SuiteList List(Caller caller)
        => new()
        {
            Suites = [.. store.Suites.Where(suite => access.MayOpen(suite, caller.User))
                .OrderBy(suite => suite.Data.Name, StringComparer.OrdinalIgnoreCase)
                .Select(suite => Summary(suite, caller.Id) with { IsOwnerless = caller.User?.IsAdmin == true && IsOwnerless(suite) })],
        };

    // A portal admin tracks what they are listed too, roles in it or not.
    private void Track(SetSuiteTracked request, Caller caller)
    {
        string userId = caller.Require().Id;
        SuiteState suite = store.Suite(request.SuiteId) is { } found && access.MayOpen(found, caller.User) ? found : throw DevException.Missing("The suite");
        if (request.Tracked)
        {
            suite.Data.TrackerIds.Add(userId);
        }
        else
        {
            suite.Data.TrackerIds.Remove(userId);
        }
    }

    private SuiteSummary Summary(SuiteState suite, string? viewer)
    {
        List<ChangeData> open = [.. Seen(suite, viewer).Where(change => !IsOver(change))];
        return new()
        {
            Id = suite.Id,
            Name = suite.Data.Name,
            Address = addresses.Suite(suite),
            State = suite.Data.State,
            Tracked = viewer is not null && suite.Data.TrackerIds.Contains(viewer),
            IsSingle = suite.Data.IsSingle,
            IsImporting = suite.Data.IsSingle && suite.Imports.Any(import => import.Problem is null),
            HasFailedImport = suite.Data.IsSingle && suite.Imports.Any(import => import.Problem is not null),
            Products = suite.Products.Count(product => access.Sees(suite.Data, viewer, product)),
            OpenChanges = open.Count,
            Waiting = open.Count(change => Waits(suite, change, viewer)),
        };
    }

    private IEnumerable<ChangeData> Seen(SuiteState suite, string? viewer)
    {
        HashSet<string> products = [.. suite.Products
            .Where(product => access.Sees(suite.Data, viewer, product) && access.Has(suite.Data, viewer, PermissionKeys.SeeChanges, product)).Select(product => product.Id)];
        return suite.Changes.Peek().Where(change => products.Contains(change.ProductId));
    }

    private bool IsOver(ChangeData change) => change.State is ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled;

    private SuiteView Page(string suiteId, Caller caller)
    {
        SuiteState suite = store.Suite(suiteId) is { } found && access.MayOpen(found, caller.User)
            ? found
            : throw DevException.Missing("The suite");
        visits.Note(suite, caller);
        SuiteData data = suite.Data;
        string? viewer = caller.Id;
        List<ProductData> seen = [.. suite.Products.Where(product => access.Sees(data, viewer, product)).OrderBy(product => product.Name, StringComparer.OrdinalIgnoreCase)];
        List<ChangeData> changes = [.. Seen(suite, viewer)];
        bool isMember = access.IsMember(data, viewer);
        return new()
        {
            Id = suite.Id,
            Name = data.Name,
            Address = addresses.Suite(suite),
            UrlId = data.UrlId,
            State = data.State,
            IsSingle = data.IsSingle,
            Products = [.. seen.Select(product => new ProductSummary
            {
                Id = product.Id,
                Name = product.Name,
                Address = addresses.Product(suite, product),
                Kind = product.Kind,
                State = product.State,
                CanReport = access.Has(data, viewer, PermissionKeys.Report, product),
                CanAdd = access.Has(data, viewer, PermissionKeys.AddChanges, product),
                CanRunAi = access.Has(data, viewer, PermissionKeys.RunAi, product),
                LatestVersion = releases.Latest(suite, product.Id)?.Version,
                OpenChanges = changes.Count(change => change.ProductId == product.Id && !IsOver(change)),
                Lines = views.Lines(suite, product.Id),
            })],
            Imports = !access.Has(data, viewer, PermissionKeys.CreateProducts) ? [] : [.. suite.Imports
                .Select(import => new ProductImport { Id = import.Id, Name = import.Product.Name, Problem = import.Problem, Url = import.Url, Branch = import.Branch, UserName = import.UserName })
                .OrderBy(import => import.Name, StringComparer.OrdinalIgnoreCase)],
            Can = access.Can(data, viewer),
            Labels = views.Labels(suite, [.. seen.Select(product => product.Id)]),
            IsOwnerless = caller.User?.IsAdmin == true && IsOwnerless(suite),
            RoleName = access.RoleOf(data, viewer) is Role own and not Role.None ? own.ToString() : null,
            IsMember = isMember,
            CanTakeOwnership = caller.User?.IsAdmin == true && !access.IsOwner(data, viewer) && access.Assumed(data, viewer) is null,
            Assumable = access.Lower(data, viewer),
            HasNoAgent = !data.IsSingle && access.Has(data, viewer, PermissionKeys.RunAi) && !access.Has(data, viewer, PermissionKeys.ManageAgents) && agentViews.Open(suite).Count == 0,
        };
    }

    private bool Waits(SuiteState suite, ChangeData change, string? viewer)
    {
        ProductData product = suite.Products.Find(change.ProductId)!;
        bool Has(string key)
            => access.Has(suite.Data, viewer, key, product);
        return viewer is not null && product.State == LifeState.Active && suite.Lines.Find(change.LineId)?.State != LifeState.Retired && change.State switch
        {
            ChangeState.Paused => change.Pause is not { } pause || (!pause.IsLimit && !pause.IsMaintenance && pause.ResumeAt is null && pause.BelowUsage is null) ? Has(PermissionKeys.RunAi) : false,
            ChangeState.Ready => change.Loop is null && Has(PermissionKeys.RunAi),
            ChangeState.Report => Has(PermissionKeys.AddChanges),
            ChangeState.Failed => Has(PermissionKeys.RunAi) || Has(PermissionKeys.Merge),
            ChangeState.Complete => Has(PermissionKeys.Merge),
            _ => false,
        };
    }

    private async Task<IdResult> Create(CreateSuite request, Caller caller, CancellationToken cancellation = default)
    {
        RequireCreator(caller);
        PortalUser user = caller.Require();
        string name = request.Name.Trim();
        if (name.Length is 0 or > 80)
        {
            throw new DevException("A suite needs a name of up to 80 characters.");
        }

        if (request.Single is { } first)
        {
            // Before anything is made, which a refusal would leave behind.
            maker.Check(first.Kind, first.StartingVersion, first.Import);
        }

        string id = Ids.New();
        await folders.CheckRoom(DataGroups.Repositories, id, cancellation);
        SuiteState space = new(id, "");
        try
        {
            if (!await folders.Resolve(space, cancellation))
            {
                throw new DevException("Where the suite would be stored cannot be reached.", 503);
            }

            await store.Run(
                () =>
                {
                    string urlId = urlIds.Choose(request.UrlId, string.Empty, value => store.Suites.Any(other => other.Data.UrlId == value || other.Id == value));
                    List<AgentData> added = [.. request.AgentIds.Distinct().Select(agentId => store.Global.Agents.Find(agentId) is { } own && own.OwnerId == user.Id ? own : throw DevException.Missing("The agent"))];
                    if (request.DefaultAgentId is { } chosen && !(request.ShareAgents && added.Any(agent => agent.Id == chosen)))
                    {
                        throw new DevException("Choose an agent that everyone who runs AI work may use.");
                    }

                    if (request.ShareAgents && added.SelectMany(agent => agents.HelpersOf(agent)).FirstOrDefault(helper => added.All(agent => agent.Id != helper.Id)) is { } lacking)
                    {
                        throw new DevException($"Choose {lacking.Name} too, which helps an agent you share.");
                    }

                    SuiteState suite = store.Create(id, space.Location);
                    SuiteData data = suite.Data;
                    data.Name = name;
                    data.UrlId = urlId;
                    data.IsSingle = request.Single is not null;
                    data.StatusMinutes = 5;
                    data.AccessVersion = 2;
                    data.Members[user.Id] = new() { Role = Role.Owner };
                    data.TrackerIds.Add(user.Id);
                    foreach (AgentData agent in added)
                    {
                        data.Added[agent.Id] = new() { IsShared = request.ShareAgents, OthersCanUse = true };
                    }

                    if (request.ShareAgents && added.Count > 0)
                    {
                        data.Defaults[DefaultUse.NewChanges] = [[request.DefaultAgentId ?? added[0].Id]];
                    }

                    if (data.IsSingle)
                    {
                        unfinished.Begin(suite.Id);
                    }
                },
                cancellation);
        }
        catch
        {
            // The identifier is new, so what is in its folders is what was just made for it.
            await folders.Delete(id, CancellationToken.None);
            throw;
        }

        if (request.Single is { } only)
        {
            await MakeOnly(new() { SuiteId = id, Name = name, Kind = only.Kind, StartingVersion = only.StartingVersion, Import = only.Import }, caller, cancellation);
        }

        return new() { Id = id };
    }

    // A single product suite is only kept with its product.
    private async Task MakeOnly(CreateProduct request, Caller caller, CancellationToken cancellation = default)
    {
        try
        {
            await maker.Make(request, caller, cancellation);
        }
        catch
        {
            await store.Run(
                () =>
                {
                    if (store.Suite(request.SuiteId) is { } suite)
                    {
                        unfinished.Discard(suite);
                    }
                },
                CancellationToken.None);
            throw;
        }
        finally
        {
            unfinished.End(request.SuiteId);
        }
    }

    private void SetState(SetSuiteState request, Caller caller)
    {
        SuiteState suite = Permitted(request.SuiteId, caller, PermissionKeys.RetireSuite);
        if (request.State == LifeState.Retired)
        {
            if (suite.Data.IsSingle && suite.Imports.Any())
            {
                throw new DevException("Cancel or delete the import first, which removes the suite.");
            }

            if (suite.Jobs.Any(job => !job.Kind.IsAside) || suite.Releases.Any(releases.IsUnderway)
                || suite.Changes.Any(change => change.State == ChangeState.Merging))
            {
                throw new DevException("Wait until no AI work, merge or release is under way.");
            }

            // One that failed is not under way, and stays to be looked at or deleted.
            foreach (ImportData import in suite.Imports.Where(import => import.Problem is null).ToList())
            {
                imports.Cancel(suite, import, caller.Id);
            }

            foreach (ReleaseData release in suite.Releases.Where(release => release.IsPublished && !release.IsRetired))
            {
                release.IsRetired = true;
                release.Files = [];
                string folder = releases.Folder(suite, release.Id);
                store.Defer(_ =>
                {
                    Paths.Delete(folder);
                    return Task.CompletedTask;
                });
            }
        }

        suite.Data.State = request.State;
    }

    private async Task<Done> Delete(DeleteSuite request, Caller caller, CancellationToken cancellation = default)
    {
        (SuiteRef reference, string name) = await store.Run(
            () =>
            {
                SuiteState suite = Permitted(request.SuiteId, caller, PermissionKeys.DeleteSuite);
                return suite.Data.State == LifeState.Retired ? (suite.Ref, suite.Data.Name) : throw new DevException("Retire it first.");
            },
            cancellation);
        await worker.Send(new DeleteSuiteData { Suite = reference }, cancellation);
        await store.Run(
            () =>
            {
                Permitted(request.SuiteId, caller, PermissionKeys.DeleteSuite);
                notifier.Withdraw(store.Suite(request.SuiteId)!);
                store.Remove(request.SuiteId);
            },
            cancellation);
        await backups.Forget(request.SuiteId, name, CancellationToken.None);
        await folders.Delete(request.SuiteId, CancellationToken.None);
        return new();
    }

    private SuiteSettings Settings(GetSuiteSettings request, Caller caller)
    {
        SuiteState suite = Permitted(request.SuiteId, caller, PermissionKeys.SuiteSettings);
        SuiteData data = suite.Data;
        return new()
        {
            Name = data.Name,
            Visibility = data.Visibility,
            Source = data.Source,
            ReportLimit = data.ReportLimit,
            CommentLimit = data.CommentLimit,
            CompactDays = data.CompactDays,
        };
    }

    private void SaveSettings(SaveSuiteSettings request, Caller caller)
    {
        SuiteState suite = Permitted(request.SuiteId, caller, PermissionKeys.SuiteSettings);
        SuiteData data = suite.Data;
        string name = request.Name.Trim();
        if (name.Length is 0 or > 80)
        {
            throw new DevException("A name has up to 80 characters.");
        }

        if (!Enum.IsDefined(request.Visibility) || !Enum.IsDefined(request.Source))
        {
            throw new DevException("Choose who sees the products and who gets their source.");
        }

        if (request.ReportLimit is < -1 or > 10_000 || request.CommentLimit is < -1 or > 10_000 || request.CompactDays is < 0 or > 3650)
        {
            throw new DevException("A limit is up to 10000 a day, and compacting takes up to 3650 days.");
        }

        if (data.IsSingle)
        {
            // The product shares the name.
            if (suite.Sole is { } sole)
            {
                names.Check(suite, name, sole.Id);
                sole.Folder = sole.FolderName;
                sole.Name = name;
            }

            foreach (ImportData import in suite.Imports)
            {
                names.Check(suite, name, import.Id);
                import.Product.Name = name;
            }
        }

        data.Name = name;
        SetAccess(suite, request.Visibility, request.Source);
        lines.Check(suite);
        data.ReportLimit = request.ReportLimit;
        data.CommentLimit = request.CommentLimit;
        data.CompactDays = request.CompactDays;
    }

    // Making something private narrows everyone to members, and only what was made private.
    private void SetAccess(SuiteState suite, Visibility visibility, Source source)
    {
        SuiteData data = suite.Data;
        if (visibility == Visibility.Private)
        {
            if (data.Visibility != Visibility.Private && data.Source == Source.Everyone)
            {
                foreach (ProductData product in suite.Products.Where(product => product.Source is null && product.Visibility is not (null or Visibility.Private)))
                {
                    product.Source = Source.Everyone;
                }
            }

            foreach (ProductData product in suite.Products.Where(product => product.Visibility is null && product.Source == Source.Everyone))
            {
                product.Source = Source.Members;
            }

            source = source == Source.Everyone ? Source.Members : source;
        }

        data.Visibility = visibility;
        data.Source = source;
    }

    private TextResult SetUrlId(SetSuiteUrlId request, Caller caller)
    {
        SuiteState suite = Permitted(request.SuiteId, caller, PermissionKeys.SuiteSettings);
        ProductData? sole = suite.Sole;
        suite.Data.UrlId = urlIds.Choose(request.UrlId, suite.Data.UrlId, value => store.Suites.Any(other => other.Id != suite.Id && (other.Data.UrlId == value || other.Id == value))
            || (suite.Data.IsSingle && suite.Products.Any(product => product != sole && product.UrlId == value)));
        if (sole is not null)
        {
            sole.UrlId = suite.Data.UrlId;
        }

        foreach (ImportData import in suite.Data.IsSingle ? suite.Imports.ToList() : [])
        {
            import.Product.UrlId = suite.Data.UrlId;
        }

        return new() { Text = sole is null ? addresses.Suite(suite) : addresses.Product(suite, sole) };
    }

    private SearchResults Search(Search request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        string text = request.Text.Trim();
        if (text.Length == 0)
        {
            return new();
        }

        bool Matches(string? value)
            => value?.Contains(text, StringComparison.OrdinalIgnoreCase) == true;
        string? Snippet(string value)
        {
            int at = value.IndexOf(text, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                return null;
            }

            int start = Math.Max(0, at - 40);
            return value[start..Math.Min(value.Length, at + text.Length + 80)].ReplaceLineEndings(" ");
        }

        List<SearchResult> results = [];
        foreach (ProductData product in suite.Products.Where(product => access.Sees(suite.Data, caller.Id, product)))
        {
            // The one product of a single product suite is what is being searched, so it goes unnamed.
            bool isSole = suite.Sole?.Id == product.Id;
            string prefix = isSole ? string.Empty : $"{product.Name} ";
            if (!isSole && Matches(product.Name))
            {
                results.Add(new() { Kind = "product", Title = product.Name, Url = addresses.Product(suite, product) });
            }

            // A rolling product's line is the product itself, found above.
            if (product.Kind == ProductKind.Maintained)
            {
                results.AddRange(views.Lines(suite, product.Id).Where(line => Matches($"{prefix}{line.Name}"))
                    .Select(line => new SearchResult { Kind = "line", Title = $"{prefix}{line.Name}", Url = line.Address }));
            }

            bool releasesSeen = access.SeesReleases(suite.Data, caller.Id, product);
            results.AddRange(suite.Releases.Peek()
                .Where(release => releasesSeen && release.ProductId == product.Id && release.IsPublished
                    && (Matches($"{prefix}{release.Version}") || Matches(release.Notes) || Matches(release.Highlights)))
                .Select(release => new SearchResult { Kind = "release", Title = $"{prefix}{release.Version}", Text = Snippet(release.Notes) ?? Snippet(release.Highlights), Url = addresses.Release(suite, release) }));
            if (!access.Has(suite.Data, caller.Id, PermissionKeys.SeeChanges, product))
            {
                continue;
            }

            bool seesWork = access.Has(suite.Data, caller.Id, PermissionKeys.SeeWork, product);
            foreach (ChangeData change in suite.Changes.Peek().Where(change => change.ProductId == product.Id).OrderByDescending(change => change.Updated))
            {
                List<PromptData> prompts = [.. change.Prepared.Concat(change.Queued).Where(prompt => prompt.IsSeenBy(caller.Id))];
                IEnumerable<string> work = !seesWork ? [] : change.Thread.Select(entry => entry.Text).Concat(prompts.Select(prompt => prompt.Text))
                    .Concat(change.Thread.SelectMany(entry => entry.Quotes).Concat(prompts.SelectMany(prompt => prompt.Quotes)).Select(quote => quote.Text))
                    .Concat(change.Thread.SelectMany(entry => entry.Answers).Concat(prompts.SelectMany(prompt => prompt.Answers)).SelectMany(answer => (string[])[answer.Question, answer.Answer]));
                string? snippet = change.Comments.Select(comment => comment.Text).Concat(work).Prepend(change.Report)
                    .Select(Snippet).FirstOrDefault(found => found is not null);
                if (snippet is not null || Matches(change.Title) || text == $"#{change.Number}")
                {
                    results.Add(new() { Kind = "change", Title = $"{prefix}#{change.Number} {change.Title}", Text = snippet, Url = addresses.Change(suite, change) });
                }
            }
        }

        return new() { Results = [.. results.Take(100)] };
    }
}
