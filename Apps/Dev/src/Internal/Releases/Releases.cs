namespace Markwardt.Portal.Dev;

/// <summary>Releases of lines: what goes in, their versions, building, retiring and restoring; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IReleases
{
    /// <summary>The folder a release's files are in.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="releaseId">The release.</param>
    /// <returns>The result.</returns>
    string Folder(SuiteState suite, string releaseId);

    /// <summary>The newest published release that is not retired.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="major">The major number to keep to.</param>
    /// <param name="minor">The minor number to keep to.</param>
    /// <returns>The result.</returns>
    ReleaseData? Latest(SuiteState suite, string productId, string? lineId = null, int? major = null, int? minor = null);

    /// <summary>The merged changes a release of a line would list.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="line">The line.</param>
    /// <returns>The result.</returns>
    IReadOnlyList<ChangeData> Pending(SuiteState suite, LineData line);

    /// <summary>What releasing a line would make.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="line">The line.</param>
    /// <returns>The result.</returns>
    ReleasePreview Preview(SuiteState suite, LineData line);

    /// <summary>Starts a release.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="line">The line.</param>
    /// <param name="userId">The user.</param>
    /// <param name="notes">The release notes.</param>
    /// <param name="added">Links named by hand.</param>
    /// <returns>The result.</returns>
    ReleaseData Make(SuiteState suite, LineData line, string userId, string notes, IReadOnlyList<VersionLink> added);

    /// <summary>Checks links given by a person.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="links">The links.</param>
    /// <returns>The result.</returns>
    IReadOnlyList<VersionLink> Links(SuiteState suite, string productId, IReadOnlyList<VersionLink> links);

    /// <summary>Retires a release, deleting its files.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    void Retire(SuiteState suite, ReleaseData release);

    /// <summary>Builds a retired release again.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <param name="userId">The user.</param>
    void Restore(SuiteState suite, ReleaseData release, string userId);

    /// <summary>Takes in what the worker says of a build.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <param name="item">What the worker reported.</param>
    void Handle(SuiteState suite, ReleaseData release, WorkerEvent item);

    /// <summary>Ends a build that failed.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <param name="error">What went wrong.</param>
    void Fail(SuiteState suite, ReleaseData release, string error);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="outbox">The requests to the worker.</param>
/// <param name="briefs">What the AI is given.</param>
/// <param name="lines">The line rules.</param>
/// <param name="machine">The changes.</param>
/// <param name="limits">The engine limits.</param>
/// <param name="people">The users.</param>
/// <param name="notifier">The notifications.</param>
/// <param name="access">The permissions.</param>
/// <param name="time">The clock.</param>
/// <param name="addresses">The readable addresses.</param>
/// <param name="behind">Keeps what changes lack of their lines.</param>
/// <param name="dependencies">What changes wait on.</param>
internal sealed class Releases(IStore store, IOutbox outbox, IBriefs briefs, ILineRules lines, IChangeMachine machine, IEngineLimits limits, IPeople people, INotifier notifier, IAccess access, TimeProvider time, IAddresses addresses, IBehind behind, IDependencies dependencies) : IReleases
{
    private readonly int outputLimit = 200_000;

    /// <inheritdoc />
    public string Folder(SuiteState suite, string releaseId)
        => Path.Combine(suite.Location, "releases", releaseId);

    /// <inheritdoc />
    public ReleaseData? Latest(SuiteState suite, string productId, string? lineId = null, int? major = null, int? minor = null)
        => suite.Releases.Where(release => release.ProductId == productId && release.IsPublished && !release.IsRetired
                && (lineId is null || release.LineId == lineId) && (major is null || release.First == major) && (minor is null || release.Second == minor))
            .OrderByDescending(release => release.First).ThenByDescending(release => release.Second).ThenByDescending(release => release.Third)
            .FirstOrDefault();

    /// <inheritdoc />
    public IReadOnlyList<ChangeData> Pending(SuiteState suite, LineData line)
    {
        List<ChangeData> changes = [.. suite.Changes.Where(change => change.LineId == line.Id && change.State == ChangeState.Merged && change.ReleaseId is null)];
        if (suite.Releases.Any(release => release.LineId == line.Id && release.IsPublished))
        {
            return [.. changes.OrderBy(change => change.Merged)];
        }

        // A line's first release also lists what came since the last release of the line it was made from.
        DateTimeOffset cutoff = line.Created;
        for (LineData? source = suite.Lines.Find(line.FromLineId); source is not null; source = suite.Lines.Find(source.FromLineId))
        {
            DateTimeOffset? released = suite.Releases.Where(release => release.LineId == source.Id && release.IsPublished && release.Time <= cutoff)
                .Select(release => (DateTimeOffset?)release.Time).Max();
            changes.AddRange(suite.Changes.Where(change => change.LineId == source.Id && change.Merged <= cutoff && (released is null || change.Merged > released)));
            if (released is not null)
            {
                break;
            }

            cutoff = source.Created;
        }

        return [.. changes.OrderBy(change => change.Merged)];
    }

    /// <inheritdoc />
    public ReleasePreview Preview(SuiteState suite, LineData line)
    {
        ProductData product = suite.Products.Find(line.ProductId)!;
        (int first, int second, int third) = Next(suite, product, line);
        IReadOnlyList<ChangeData> pending = Pending(suite, line);
        List<UsedLine> releaseFirst = [];
        List<VersionLink> links = [];
        foreach (LineData used in line.Uses.Select(suite.Lines.Find).OfType<LineData>())
        {
            ProductData other = suite.Products.Find(used.ProductId)!;
            ReleaseData? latest = Latest(suite, other.Id, used.Id);
            if (latest is null || suite.Changes.Any(change => change.LineId == used.Id && change.State == ChangeState.Merged && change.ReleaseId is null))
            {
                releaseFirst.Add(new() { ProductId = other.Id, ProductName = other.Name, LineId = used.Id, LineName = LineName(other, used), Address = addresses.Line(suite, used) });
            }
            else
            {
                links.Add(new() { ProductId = other.Id, ProductName = other.Name, Version = latest.Version });
            }
        }

        List<string> warnings = [];
        if (pending.Count == 0 && suite.Releases.Any(release => release.LineId == line.Id && release.IsPublished))
        {
            warnings.Add("Nothing has been merged since the last release.");
        }

        string? blocked = product.State == LifeState.Retired || suite.Data.State == LifeState.Retired || line.State == LifeState.Retired ? "It is retired."
            : suite.Releases.Any(release => release.LineId == line.Id && release.JobId is not null) ? "A release is already being made."
            : suite.Changes.Any(change => change.LineId == line.Id && change.State == ChangeState.Merging && change.JobId is not null) ? "A merge is under way."
            : releaseFirst.Count > 0 ? $"Release {string.Join(" and ", releaseFirst.Select(used => used.LineName == used.ProductName ? used.ProductName : $"{used.ProductName} {used.LineName}"))} first."
            : null;
        return new()
        {
            Version = $"{first}.{second}.{third}",
            Changes = [.. pending.Select(change => new ReleasedChange { ChangeId = change.Id, Number = change.Number, Title = change.Title, Address = addresses.Change(suite, change) })],
            Links = links,
            OtherLinks = [.. suite.Releases
                .Where(release => release.IsPublished && !release.IsRetired && release.ProductId != product.Id && links.All(link => link.ProductId != release.ProductId))
                .GroupBy(release => release.LineId)
                .Select(group => Latest(suite, group.First().ProductId, group.Key)!)
                .Select(release => new VersionLink { ProductId = release.ProductId, ProductName = suite.Products.Find(release.ProductId)!.Name, Version = release.Version })],
            ReleaseFirst = releaseFirst,
            Warnings = warnings,
            Blocked = blocked,
        };
    }

    /// <inheritdoc />
    public ReleaseData Make(SuiteState suite, LineData line, string userId, string notes, IReadOnlyList<VersionLink> added)
    {
        ReleasePreview preview = Preview(suite, line);
        if (preview.Blocked is not null)
        {
            throw new DevException(preview.Blocked);
        }

        ProductData product = suite.Products.Find(line.ProductId)!;
        (int first, int second, int third) = Next(suite, product, line);
        ReleaseData release = new()
        {
            Id = Ids.New(),
            ProductId = product.Id,
            LineId = line.Id,
            Version = preview.Version,
            First = first,
            Second = second,
            Third = third,
            Time = time.GetUtcNow(),
            State = RunState.Waiting,
            Notes = notes,
            UserId = userId,
            ChangeIds = [.. preview.Changes.Select(change => change.ChangeId)],
            Links = [.. preview.Links, .. Links(suite, product.Id, added).Where(link => preview.Links.All(auto => auto.ProductId != link.ProductId || auto.Version != link.Version))],
        };
        release.BuiltAgainst = [.. BuiltAgainst(suite, line, preview.Links)];
        suite.Releases.Add(release);
        Build(suite, release, userId, null);
        return release;
    }

    /// <inheritdoc />
    public IReadOnlyList<VersionLink> Links(SuiteState suite, string productId, IReadOnlyList<VersionLink> links)
        => [.. links.Select(link => suite.Releases.Any(release => release.ProductId == link.ProductId && release.ProductId != productId && release.Version == link.Version && release.IsPublished)
            ? new VersionLink { ProductId = link.ProductId, ProductName = suite.Products.Find(link.ProductId)!.Name, Version = link.Version }
            : throw new DevException("A link names a release of another product."))];

    /// <inheritdoc />
    public void Retire(SuiteState suite, ReleaseData release)
    {
        if (!release.IsPublished || release.IsRetired || release.JobId is not null)
        {
            throw new DevException("Only a published release can be retired.");
        }

        if (suite.Releases.FirstOrDefault(other => other.BuiltAgainst.Contains(release.Id) && !other.IsRetired && (other.IsPublished || other.JobId is not null)) is { } user)
        {
            throw new DevException($"{suite.Products.Find(user.ProductId)!.Name} {user.Version} was built against it, so that has to be retired first.");
        }

        release.IsRetired = true;
        release.Files = [];
        string folder = Folder(suite, release.Id);
        store.Defer(_ =>
        {
            Paths.Delete(folder);
            return Task.CompletedTask;
        });
    }

    /// <inheritdoc />
    public void Restore(SuiteState suite, ReleaseData release, string userId)
    {
        ProductData product = suite.Products.Find(release.ProductId)!;
        if (!release.IsRetired || release.JobId is not null)
        {
            throw new DevException("Only a retired release can be restored.");
        }

        if (product.State == LifeState.Retired || suite.Data.State == LifeState.Retired)
        {
            throw new DevException("Restore the product first.");
        }

        if (release.BuiltAgainst.Select(suite.Releases.Find).OfType<ReleaseData>().FirstOrDefault(other => other.IsRetired) is { } needed)
        {
            throw new DevException($"Restore {suite.Products.Find(needed.ProductId)!.Name} {needed.Version} first, which it was built against.");
        }

        release.State = RunState.Waiting;
        release.Failure = null;
        release.IsRebuilding = true;
        Build(suite, release, userId, release.Commit);
    }

    /// <inheritdoc />
    public void Handle(SuiteState suite, ReleaseData release, WorkerEvent item)
    {
        switch (item.Kind)
        {
            case WorkerEventKind.Queued or WorkerEventKind.Started:
                release.State = item.Kind == WorkerEventKind.Queued ? RunState.Waiting : RunState.Running;
                break;
            case WorkerEventKind.Status:
                Print(release, item.Text + "\n");
                break;
            case WorkerEventKind.Output:
                Print(release, item.Text);
                break;
            case WorkerEventKind.Fixed:
                Fixed(suite, release, item);
                break;
            case WorkerEventKind.Highlights:
                release.Highlights = item.Text;
                break;
            case WorkerEventKind.Usage when suite.Data.Engines.FirstOrDefault(engine => engine.Id == release.EngineId) is { } engine:
                limits.Record(engine, item.Tokens, item.Windows);
                break;
            case WorkerEventKind.LimitReached:
                if (suite.Data.Engines.FirstOrDefault(used => used.Id == release.EngineId) is { } limited)
                {
                    limited.BlockedUntil = item.ResetsAt ?? time.GetUtcNow().AddHours(1);
                }

                outbox.Add(new CancelJob { JobId = release.JobId! });
                Fail(suite, release, "The engine reached its usage limit.");
                break;
            case WorkerEventKind.Failed:
                Fail(suite, release, item.Text);
                break;
            case WorkerEventKind.Finished when item.Success:
                Publish(suite, release, item);
                break;
            case WorkerEventKind.Finished:
                Fail(suite, release, item.Text.Length > 0 ? item.Text : "The build failed.");
                break;
            default:
                break;
        }
    }

    /// <inheritdoc />
    public void Fail(SuiteState suite, ReleaseData release, string error)
    {
        release.JobId = null;
        release.Failure = error;

        // A rebuild that fails leaves the release as retired as it was.
        release.State = release.IsRebuilding ? RunState.Succeeded : RunState.Failed;
        release.IsRebuilding = false;
        string folder = Folder(suite, release.Id);
        store.Defer(_ =>
        {
            Paths.Delete(folder);
            return Task.CompletedTask;
        });
        notifier.Notify([release.UserId], $"{suite.Products.Find(release.ProductId)!.Name} {release.Version}", "The release failed", $"releases/{release.Id}");
        machine.PumpMerges(suite);
    }

    // A file another release already has, the same in every byte, is kept once.
    private void Share(SuiteState suite, ReleaseData release)
    {
        List<(string Checksum, string Path)> others = [.. suite.Releases.Where(other => other.Id != release.Id && !other.IsRetired)
            .SelectMany(other => other.Files.Select(file => (file.Sha256, System.IO.Path.Combine(Folder(suite, other.Id), file.Name))))];
        List<(string Existing, string Target)> same = [.. release.Files.Join(others, file => file.Sha256, other => other.Checksum, (file, other) => (other.Path, Path.Combine(Folder(suite, release.Id), file.Name)))
            .GroupBy(pair => pair.Item2)
            .Select(group => group.First())];
        if (same.Count == 0)
        {
            return;
        }

        store.Defer(_ =>
        {
            foreach ((string existing, string target) in same.Where(pair => File.Exists(pair.Existing) && File.Exists(pair.Target)))
            {
                Paths.Link(existing, target);
            }

            return Task.CompletedTask;
        });
    }

    private void Publish(SuiteState suite, ReleaseData release, WorkerEvent item)
    {
        string folder = Folder(suite, release.Id);
        release.Files = [.. item.Files.Where(file => file.Name == Path.GetFileName(file.Name) && File.Exists(Path.Combine(folder, file.Name)))];
        release.Commit = item.Commit ?? release.Commit;
        release.State = RunState.Succeeded;
        release.JobId = null;
        release.Failure = null;
        Share(suite, release);
        if (release.IsRebuilding)
        {
            release.IsRebuilding = false;
            release.IsRetired = false;
            machine.PumpMerges(suite);
            return;
        }

        release.IsPublished = true;
        release.Time = time.GetUtcNow();
        ProductData product = suite.Products.Find(release.ProductId)!;
        List<string> trackers = [release.UserId];
        foreach (ChangeData change in release.ChangeIds.Select(suite.Changes.Find).OfType<ChangeData>().Where(change => change.LineId == release.LineId && change.State == ChangeState.Merged))
        {
            change.State = ChangeState.Released;
            change.ReleaseId = release.Id;
            machine.Touch(change, null);
            trackers.AddRange(change.TrackerIds.Except(change.UntrackerIds));
        }

        notifier.Notify(
            access.Actual<IReadOnlyList<string>>(() => [.. trackers.Where(id => access.Has(suite.Data, id, PermissionKeys.SeeChanges, product))]),
            $"{product.Name} {release.Version}",
            "Released",
            $"releases/{release.Id}");
        machine.PumpMerges(suite);
    }

    private void Fixed(SuiteState suite, ReleaseData release, WorkerEvent item)
    {
        DateTimeOffset now = time.GetUtcNow();
        string title = item.Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Fixes before release";
        ChangeData change = new()
        {
            // The worker keeps what it fixed under the job's ID, so the change's diff is found by it.
            Id = item.JobId,
            Number = ++suite.Products.Find(release.ProductId)!.NextNumber,
            ProductId = release.ProductId,
            LineId = release.LineId,
            Title = title.Length <= 100 ? title : title[..100],
            Report = item.Text,
            ReporterId = release.UserId,
            State = ChangeState.Merged,
            Created = now,
            Updated = now,
            Merged = now,
            Commit = item.Commit,
            WorkedOn = true,
            HasCopy = true,
            HasFiles = true,
            CreditIds = [release.UserId],
            Thread = [new() { Id = Ids.New(), Kind = ThreadEntryKind.Summary, Text = item.Text, Time = now }],
        };
        suite.Changes.Add(change);
        release.ChangeIds.Add(change.Id);
        dependencies.Landed(suite, change);
        behind.Count(suite, release.LineId);
    }

    private void Print(ReleaseData release, string text)
    {
        if (release.Output.Length < outputLimit)
        {
            release.Output += text;
        }
    }

    private IEnumerable<string> BuiltAgainst(SuiteState suite, LineData line, IReadOnlyList<VersionLink> direct)
    {
        Dictionary<string, ReleaseData> chosen = [];
        Queue<ReleaseData> waiting = new(direct.Select(link => suite.Releases.First(release => release.ProductId == link.ProductId && release.Version == link.Version && release.IsPublished)));
        while (waiting.TryDequeue(out ReleaseData? next))
        {
            if (chosen.TryAdd(next.ProductId, next))
            {
                foreach (ReleaseData further in next.BuiltAgainst.Select(suite.Releases.Find).OfType<ReleaseData>())
                {
                    waiting.Enqueue(further);
                }
            }
        }

        foreach (LineData used in lines.Closure(suite, line).Where(used => !chosen.ContainsKey(used.ProductId)))
        {
            if (Latest(suite, used.ProductId, used.Id) is { } latest)
            {
                chosen[used.ProductId] = latest;
            }
        }

        return chosen.Values.Select(release => release.Id);
    }

    private (int First, int Second, int Third) Next(SuiteState suite, ProductData product, LineData line)
    {
        IEnumerable<ReleaseData> taken = suite.Releases.Where(release => release.ProductId == product.Id && (release.IsPublished || release.JobId is not null));
        if (product.Kind == ProductKind.Rolling)
        {
            DateTimeOffset now = time.GetUtcNow();
            return (now.Year, now.Month, taken.Where(release => release.First == now.Year && release.Second == now.Month).Select(release => release.Third).DefaultIfEmpty(0).Max() + 1);
        }

        return (line.Major ?? 0, line.Minor ?? 0, taken.Where(release => release.LineId == line.Id).Select(release => release.Third).DefaultIfEmpty(-1).Max() + 1);
    }

    private void Build(SuiteState suite, ReleaseData release, string userId, string? commit)
    {
        ProductData product = suite.Products.Find(release.ProductId)!;
        LineData line = suite.Lines.Find(release.LineId)!;
        EngineData? engine = briefs.DefaultEngine(suite, product);
        if (engine is not null && (engine.NeedsKey || limits.IsOver(engine)))
        {
            engine = null;
        }

        (string? model, string? effort) = engine is null ? (null, null) : briefs.Settings(engine, null, null);
        release.EngineId = engine?.Id;
        release.JobId = Ids.New();
        string[] releasing = [nameof(ActionKind.Check), nameof(ActionKind.Publish)];
        Dictionary<string, string> secrets = product.Secrets
            .Where(secret => secret.Value.Length > 0 && secret.Actions.Any(name => releasing.Contains(name, StringComparer.OrdinalIgnoreCase)))
            .ToDictionary(secret => secret.Name, secret => secret.Value);
        List<ProductSource> uses = [.. release.BuiltAgainst.Select(suite.Releases.Find).OfType<ReleaseData>().Select(used => new ProductSource
        {
            ProductId = used.ProductId,
            Name = suite.Products.Find(used.ProductId)!.FolderName,
            LineId = used.LineId,
            Commit = used.Commit,
            ReleaseFolder = Folder(suite, used.Id),
        })];
        Directory.CreateDirectory(Folder(suite, release.Id));
        outbox.Add(
            new BuildRelease
            {
                JobId = release.JobId,
                Suite = suite.Ref,
                ProductId = product.Id,
                ProductName = product.Name,
                ProductFolder = product.FolderName,
                LineId = line.Id,
                Version = release.Version,
                Commit = commit,
                Uses = uses,
                Secrets = secrets,
                Engine = engine is null ? null : new() { EngineId = engine.Id, Provider = engine.Provider, ApiKey = engine.ApiKey, SignIn = engine.SignInId, Server = engine.Server, Model = model, Effort = effort },
                Instructions = briefs.Guide(suite, product, InstructionKind.Release) is { Length: > 0 } guide
                    ? $"{briefs.Instructions(suite, line)}\n\n## Instructions for releasing\n{guide}"
                    : briefs.Instructions(suite, line),
                SummaryInstructions = briefs.Guide(suite, product, InstructionKind.Release),
                ChangeTitles = [.. release.ChangeIds.Select(suite.Changes.Find).OfType<ChangeData>().Select(change => change.Title)],
                OutputFolder = Folder(suite, release.Id),
                Credits = people.Contributors([userId]),
            },
            release.JobId);
    }

    private string LineName(ProductData product, LineData line)
        => product.Kind == ProductKind.Rolling ? product.Name : $"{line.Major}.{line.Minor}";
}
