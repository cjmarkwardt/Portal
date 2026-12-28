namespace Markwardt.Portal.Dev;

/// <summary>Requests about suites: their pages, settings, life, labels, search and backups.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="editor">The starting roles.</param>
/// <param name="views">The views.</param>
/// <param name="releases">The releases.</param>
/// <param name="invites">The invite links.</param>
/// <param name="folders">The suite folders.</param>
/// <param name="backups">The backups.</param>
/// <param name="worker">The worker.</param>
/// <param name="urlIds">The URL IDs.</param>
/// <param name="addresses">The readable addresses.</param>
internal sealed class SuiteHandlers(IStore store, IGuard guard, IAccess access, ITableEditor editor, IViews views, IReleases releases, IInvites invites, ISuiteFolders folders, IBackups backups, IWorkerClient worker, IUrlIds urlIds, IAddresses addresses) : IHandlers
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
            return await store.Run(() => Page(request.SuiteId, caller), cancellation);
        });
        rpc.Add<CreateSuite, IdResult>(Create);
        rpc.Do<SetSuiteState>(SetState);
        rpc.Run<SetSuiteUrlId, TextResult>(SetUrlId);
        rpc.Add<DeleteSuite, Done>(Delete);
        rpc.Run<GetSuiteSettings, SuiteSettings>(Settings);
        rpc.Do<SaveSuiteSettings>(SaveSettings);
        rpc.Run<SaveLabel, IdResult>(SaveLabel);
        rpc.Do<RemoveLabel>(RemoveLabel);
        rpc.Run<Search, SearchResults>(Search);
        rpc.Add<GetResources, ResourceUse>(async (request, caller, cancellation) =>
        {
            SuiteRef suite = await store.Run(() => Permitted(request.SuiteId, caller, PermissionKeys.Resources).Ref, cancellation);
            return await worker.Send(new GetSuiteResources { Suite = suite }, cancellation);
        });
        rpc.Add<BackupNow, Done>(async (request, caller, cancellation) =>
        {
            await store.Run(
                () =>
                {
                    if (Permitted(request.SuiteId, caller, PermissionKeys.SuiteSettings).Data.BackupLocation.Length == 0)
                    {
                        throw new DevException("Set a backup folder first.");
                    }
                },
                cancellation);
            await backups.Make(request.SuiteId, cancellation);
            string? error = await store.Run(() => store.Suite(request.SuiteId)?.Data.BackupError, cancellation);
            return error is null ? new Done() : throw new DevException($"The backup failed: {error}");
        });
        rpc.Add<RestoreSuiteBackup, Done>(async (request, caller, cancellation) =>
        {
            await store.Run(() => Permitted(request.SuiteId, caller, PermissionKeys.SuiteSettings), cancellation);
            await backups.Restore(request.SuiteId, request.Backup, cancellation);
            return new Done();
        });
        rpc.Add<RestoreBackup, IdResult>(async (request, caller, cancellation) =>
        {
            RequireCreator(caller);
            return new IdResult { Id = await backups.Recreate(request.BackupFolder, request.Location, caller, cancellation) };
        });
    }

    private void RequireCreator(Caller caller)
    {
        if (!caller.Require().Can("create-suites"))
        {
            throw DevException.Forbidden("You may not create suites.");
        }
    }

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
            Suites = [.. store.Suites.Where(suite => caller.User?.IsAdmin == true || access.SeesSuite(suite, caller.Id))
                .OrderBy(suite => suite.Data.Name, StringComparer.OrdinalIgnoreCase)
                .Select(suite => Summary(suite, caller.Id))],
        };

    private SuiteSummary Summary(SuiteState suite, string? viewer)
    {
        List<ChangeData> open = [.. Seen(suite, viewer).Where(change => !IsOver(change))];
        return new()
        {
            Id = suite.Id,
            Name = suite.Data.Name,
            Address = addresses.Suite(suite),
            State = suite.Data.State,
            Products = suite.Products.Count(product => access.Sees(suite.Data, viewer, product)),
            OpenChanges = open.Count,
            Waiting = open.Count(change => Waits(suite, change, viewer)),
        };
    }

    private IEnumerable<ChangeData> Seen(SuiteState suite, string? viewer)
    {
        HashSet<string> products = [.. suite.Products
            .Where(product => access.Sees(suite.Data, viewer, product) && access.Has(suite.Data, viewer, PermissionKeys.SeeChanges, product)).Select(product => product.Id)];
        return suite.Changes.Where(change => products.Contains(change.ProductId));
    }

    private bool IsOver(ChangeData change) => change.State is ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled;

    private SuiteView Page(string suiteId, Caller caller)
    {
        SuiteState suite = store.Suite(suiteId) is { } found && (caller.User?.IsAdmin == true || access.SeesSuite(found, caller.Id))
            ? found
            : throw DevException.Missing("The suite");
        SuiteData data = suite.Data;
        string? viewer = caller.Id;
        List<ProductData> seen = [.. suite.Products.Where(product => access.Sees(data, viewer, product)).OrderBy(product => product.Name, StringComparer.OrdinalIgnoreCase)];
        List<ChangeData> changes = [.. Seen(suite, viewer)];
        bool isMember = viewer is not null && data.Members.ContainsKey(viewer);
        return new()
        {
            Id = suite.Id,
            Name = data.Name,
            Address = addresses.Suite(suite),
            UrlId = data.UrlId,
            State = data.State,
            Products = [.. seen.Select(product => new ProductSummary
            {
                Id = product.Id,
                Name = product.Name,
                Address = addresses.Product(suite, product),
                Kind = product.Kind,
                State = product.State,
                LatestVersion = releases.Latest(suite, product.Id)?.Version,
                OpenChanges = changes.Count(change => change.ProductId == product.Id && !IsOver(change)),
                Lines = views.Lines(suite, product.Id),
            })],
            Can = access.Can(data, viewer),
            Unassigned = [.. changes.Where(change => change.LineId is null && change.State == ChangeState.Open)
                .OrderByDescending(change => change.Updated).Select(change => views.Change(suite, change, caller))],
            Waiting = [.. changes.Where(change => Waits(suite, change, viewer)).OrderByDescending(change => change.Updated).Select(change => views.Change(suite, change, caller))],
            Labels = [.. data.Labels.Where(label => label.ProductId is null || seen.Any(product => product.Id == label.ProductId))
                .Select(label => new Label { Id = label.Id, Name = label.Name, Color = label.Color, ProductId = label.ProductId })],
            BackupWarning = data.BackupError is { } error && access.Has(data, viewer, PermissionKeys.SuiteSettings) ? $"Backups are failing: {error}" : null,
            RoleName = isMember && data.Members[viewer!].RoleId != Roles.SignedIn ? access.RoleName(data, data.Members[viewer!].RoleId) : null,
            IsMember = isMember,
            CanTakeOwnership = caller.User?.IsAdmin == true && !access.IsOwner(data, viewer),
        };
    }

    private bool Waits(SuiteState suite, ChangeData change, string? viewer)
    {
        ProductData product = suite.Products.Find(change.ProductId)!;
        bool Has(string key)
            => access.Has(suite.Data, viewer, key, product);
        return viewer is not null && product.State == LifeState.Active && change.State switch
        {
            ChangeState.Paused => change.Pause is not { } pause || (!pause.IsLimit && pause.ResumeAt is null && pause.BelowUsage is null) ? Has(PermissionKeys.RunAi) : false,
            ChangeState.Ready => change.Loop is null && Has(PermissionKeys.RunAi),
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

        IReadOnlyList<ModelOption> models = await Models(cancellation);
        string id = await store.Run(
            () =>
            {
                // Before the folder is made, which a refusal would leave behind.
                string urlId = urlIds.Choose(request.UrlId, string.Empty, value => store.Suites.Any(other => other.Data.UrlId == value));
                string location = folders.Prepare(request.Location, name);
                SuiteState suite = store.Create(Ids.New(), location);
                SuiteData data = suite.Data;
                data.Name = name;
                data.UrlId = urlId;
                data.StatusMinutes = 5;
                data.BackupHours = 24;
                data.BackupLocation = folders.Backup(request.BackupLocation, location);
                editor.Start(data);
                data.Members[user.Id] = new() { RoleId = Roles.Owner };
                EngineData engine = new() { Id = Ids.New(), Name = "Claude", Provider = ProviderKind.Claude, Models = [.. models], LimitPeriodHours = 24 };
                data.Engines.Add(engine);
                data.DefaultEngineId = engine.Id;
                return suite.Id;
            },
            cancellation);
        return new() { Id = id };
    }

    private async Task<IReadOnlyList<ModelOption>> Models(CancellationToken cancellation = default)
    {
        try
        {
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(TimeSpan.FromSeconds(15));
            ModelList list = await worker.Send(new ListProviderModels { Provider = ProviderKind.Claude }, limit.Token);
            if (list.Models.Count > 0)
            {
                return [.. list.Models.Where(model => model.Version is null)];
            }
        }
        catch (Exception exception) when (exception is DevException or OperationCanceledException)
        {
        }

        string[] efforts = ["medium", "low", "high"];
        return [.. new[] { "sonnet", "opus", "haiku" }.Select(model => new ModelOption { Name = model, Efforts = efforts })];
    }

    private void SetState(SetSuiteState request, Caller caller)
    {
        SuiteState suite = Permitted(request.SuiteId, caller, PermissionKeys.RetireSuite);
        if (request.State == LifeState.Retired)
        {
            if (suite.Jobs.Any(job => job.Kind != JobKind.Title) || suite.Releases.Any(release => release.JobId is not null)
                || suite.Changes.Any(change => change.State == ChangeState.Merging))
            {
                throw new DevException("Wait until no AI work, merge or release is under way.");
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
        SuiteRef reference = await store.Run(
            () =>
            {
                SuiteState suite = Permitted(request.SuiteId, caller, PermissionKeys.DeleteSuite);
                return suite.Data.State == LifeState.Retired ? suite.Ref : throw new DevException("Retire it first.");
            },
            cancellation);
        await worker.Send(new DeleteSuiteData { Suite = reference }, cancellation);
        await store.Run(
            () =>
            {
                Permitted(request.SuiteId, caller, PermissionKeys.DeleteSuite);
                foreach (NotificationData notification in store.Global.Notifications.Where(item => item.Url == $"suites/{request.SuiteId}").ToList())
                {
                    store.Global.Notifications.Remove(notification.Id);
                }

                store.Remove(request.SuiteId);
                store.Defer(_ =>
                {
                    folders.Delete(reference.Location);
                    return Task.CompletedTask;
                });
            },
            cancellation);
        return new();
    }

    private SuiteSettings Settings(GetSuiteSettings request, Caller caller)
    {
        SuiteState suite = Permitted(request.SuiteId, caller, PermissionKeys.SuiteSettings);
        SuiteData data = suite.Data;
        return new()
        {
            Name = data.Name,
            StatusMinutes = data.StatusMinutes,
            Location = suite.Location,
            BackupLocation = data.BackupLocation,
            BackupHours = data.BackupHours,
            LastBackup = data.LastBackup,
            BackupError = data.BackupError,
            Backups = backups.List(data.BackupLocation, suite.Id),
        };
    }

    private void SaveSettings(SaveSuiteSettings request, Caller caller)
    {
        SuiteState suite = Permitted(request.SuiteId, caller, PermissionKeys.SuiteSettings);
        SuiteData data = suite.Data;
        string name = request.Name.Trim();
        if (name.Length is 0 or > 80 || request.StatusMinutes is < 1 or > 1440 || request.BackupHours is < 1 or > 24 * 30)
        {
            throw new DevException("Give a name, status updates of 1 to 1440 minutes and backups every 1 to 720 hours.");
        }

        data.Name = name;
        data.StatusMinutes = request.StatusMinutes;
        data.BackupHours = request.BackupHours;
        string backup = folders.Backup(request.BackupLocation, suite.Location);
        if (backup != data.BackupLocation)
        {
            data.BackupLocation = backup;
            data.LastBackup = null;
            data.LastBackupTry = null;
            data.BackupError = null;
        }
    }

    private TextResult SetUrlId(SetSuiteUrlId request, Caller caller)
    {
        SuiteState suite = Permitted(request.SuiteId, caller, PermissionKeys.SuiteSettings);
        suite.Data.UrlId = urlIds.Choose(request.UrlId, suite.Data.UrlId, value => store.Suites.Any(other => other.Id != suite.Id && other.Data.UrlId == value));
        return new() { Text = addresses.Suite(suite) };
    }

    private void RequireLabel(SuiteState suite, Caller caller, string? productId)
    {
        if (productId is null)
        {
            guard.Require(suite, caller, PermissionKeys.SuiteLabels);
        }
        else
        {
            guard.Require(suite, caller, PermissionKeys.ProductLabels, suite.Products.Find(productId) ?? throw DevException.Missing("The product"));
        }
    }

    private IdResult SaveLabel(SaveLabel request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        LabelData? label = suite.Data.Labels.FirstOrDefault(item => item.Id == request.Label.Id);
        if (request.Label.Id.Length > 0 && label is null)
        {
            throw DevException.Missing("The label");
        }

        RequireLabel(suite, caller, label is null ? request.Label.ProductId : label.ProductId);
        string name = request.Label.Name.Trim();
        if (name.Length is 0 or > 40 || !Regex.IsMatch(request.Label.Color, "^(#[0-9a-fA-F]{3,8}|[a-zA-Z]{3,20})$"))
        {
            throw new DevException("A label needs a name of up to 40 characters and a color.");
        }

        // A label shows beside those of the suite, or of its product, so among them its name tells it apart.
        string? productId = label is null ? request.Label.ProductId : label.ProductId;
        if (suite.Data.Labels.Any(other => other != label && (other.ProductId == productId || other.ProductId is null || productId is null) && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new DevException($"There is already a label named '{name}'.");
        }

        if (label is null)
        {
            label = new() { Id = Ids.New(), ProductId = request.Label.ProductId };
            suite.Data.Labels.Add(label);
        }

        label.Name = name;
        label.Color = request.Label.Color;
        return new() { Id = label.Id };
    }

    private void RemoveLabel(RemoveLabel request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        LabelData label = suite.Data.Labels.FirstOrDefault(item => item.Id == request.LabelId) ?? throw DevException.Missing("The label");
        RequireLabel(suite, caller, label.ProductId);
        suite.Data.Labels.Remove(label);
        foreach (ChangeData change in suite.Changes)
        {
            change.LabelIds.Remove(label.Id);
        }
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
            if (Matches(product.Name))
            {
                results.Add(new() { Kind = "product", Title = product.Name, Url = addresses.Product(suite, product) });
            }

            // A rolling product's line is the product itself, found above.
            if (product.Kind == ProductKind.Maintained)
            {
                results.AddRange(views.Lines(suite, product.Id).Where(line => Matches($"{product.Name} {line.Name}"))
                    .Select(line => new SearchResult { Kind = "line", Title = $"{product.Name} {line.Name}", Url = line.Address }));
            }

            results.AddRange(suite.Releases
                .Where(release => release.ProductId == product.Id && release.IsPublished
                    && (Matches($"{product.Name} {release.Version}") || Matches(release.Notes) || Matches(release.Highlights)))
                .Select(release => new SearchResult { Kind = "release", Title = $"{product.Name} {release.Version}", Text = Snippet(release.Notes) ?? Snippet(release.Highlights), Url = addresses.Release(suite, release) }));
            if (!access.Has(suite.Data, caller.Id, PermissionKeys.SeeChanges, product))
            {
                continue;
            }

            foreach (ChangeData change in suite.Changes.Where(change => change.ProductId == product.Id).OrderByDescending(change => change.Updated))
            {
                string? snippet = change.Comments.Select(comment => comment.Text).Concat(change.Thread.Select(entry => entry.Text)).Prepend(change.Report)
                    .Select(Snippet).FirstOrDefault(found => found is not null);
                if (snippet is not null || Matches(change.Title) || text == $"#{change.Number}")
                {
                    results.Add(new() { Kind = "change", Title = $"{product.Name} #{change.Number} {change.Title}", Text = snippet, Url = addresses.Change(suite, change) });
                }
            }
        }

        return new() { Results = [.. results.Take(100)] };
    }
}
