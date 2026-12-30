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

    /// <summary>Whether a release is being made or made again, also while it waits.</summary>
    /// <param name="release">The release.</param>
    /// <returns>Whether so.</returns>
    bool IsUnderway(ReleaseData release);

    /// <summary>Whether nothing has begun on a release, which waits and can be given up.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <returns>Whether so.</returns>
    bool IsWaiting(SuiteState suite, ReleaseData release);

    /// <summary>Gives up a release that waits for an agent: none is made.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    void Withdraw(SuiteState suite, ReleaseData release);

    /// <summary>Takes a release that waits for something on, once that is there.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    void Proceed(SuiteState suite, ReleaseData release);

    /// <summary>Takes in AI work for a release that ended well.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    /// <param name="text">What the AI said.</param>
    /// <param name="commit">The checkpoint of what it fixed.</param>
    void Completed(SuiteState suite, JobData job, string text, string? commit);

    /// <summary>Takes in AI work for a release that failed.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    /// <param name="error">What went wrong.</param>
    void Failed(SuiteState suite, JobData job, string error);

    /// <summary>Cuts off AI work for a release, which waits for what can take it up.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    void CutOff(SuiteState suite, JobData job);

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
/// <param name="jobs">The AI work.</param>
/// <param name="agents">Who does it.</param>
/// <param name="people">The users.</param>
/// <param name="notifier">The notifications.</param>
/// <param name="access">The permissions.</param>
/// <param name="time">The clock.</param>
/// <param name="addresses">The readable addresses.</param>
/// <param name="behind">Keeps what changes lack of their lines.</param>
/// <param name="dependencies">What changes wait on.</param>
internal sealed class Releases(IStore store, IOutbox outbox, IBriefs briefs, ILineRules lines, IChangeMachine machine, IJobs jobs, IAgents agents, IPeople people, INotifier notifier, IAccess access, TimeProvider time, IAddresses addresses, IBehind behind, IDependencies dependencies) : IReleases
{
    private readonly int outputLimit = 200_000;
    private readonly int fixes = 3;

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
            : suite.Releases.Any(release => release.LineId == line.Id && IsUnderway(release)) ? "A release is already being made."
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
            Stage = preview.Changes.Count > 0 ? ReleaseStage.Summarizing : ReleaseStage.Building,
            Notes = notes,
            UserId = userId,
            ChangeIds = [.. preview.Changes.Select(change => change.ChangeId)],
            Links = [.. preview.Links, .. Links(suite, product.Id, added).Where(link => preview.Links.All(auto => auto.ProductId != link.ProductId || auto.Version != link.Version))],
        };
        release.BuiltAgainst = [.. BuiltAgainst(suite, line, preview.Links)];
        suite.Releases.Add(release);
        Proceed(suite, release);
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
        if (!release.IsPublished || release.IsRetired || IsUnderway(release))
        {
            throw new DevException("Only a published release can be retired.");
        }

        if (suite.Releases.FirstOrDefault(other => other.BuiltAgainst.Contains(release.Id) && !other.IsRetired && (other.IsPublished || IsUnderway(other))) is { } user)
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
        if (!release.IsRetired || IsUnderway(release))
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
        release.Stage = ReleaseStage.Building;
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
            case WorkerEventKind.Failed:
                Fail(suite, release, item.Text);
                break;
            case WorkerEventKind.Finished when item.Success:
                Publish(suite, release, item);
                break;
            case WorkerEventKind.Finished when item.IsFixable && !release.IsRebuilding && release.Fixes < fixes:
                release.JobId = null;
                release.State = RunState.Waiting;
                release.Stage = ReleaseStage.Fixing;
                release.FixHead ??= item.Commit;
                release.Problem = item.Text;
                Print(release, "The check failed; the AI is to fix it.\n");
                Proceed(suite, release);
                break;
            case WorkerEventKind.Finished:
                string what = item.IsFixable ? $"The check failed.\n{item.Text}" : item.Text;
                Fail(suite, release, what.Length > 0 ? what : "The build failed.");
                break;
            default:
                break;
        }
    }

    /// <inheritdoc />
    public bool IsUnderway(ReleaseData release)
        => release.State is RunState.Waiting or RunState.Running;

    /// <inheritdoc />
    public bool IsWaiting(SuiteState suite, ReleaseData release)
        => IsUnderway(release) && !release.IsRebuilding && (release.JobId is null || suite.Jobs.Find(release.JobId) is { Delivered: null });

    /// <inheritdoc />
    public void Withdraw(SuiteState suite, ReleaseData release)
    {
        if (!IsWaiting(suite, release))
        {
            throw new DevException("Only a release that waits for an agent can be withdrawn.");
        }

        if (suite.Jobs.Find(release.JobId) is { } job)
        {
            jobs.Cancel(suite, job);
        }

        DropFix(suite, release);
        suite.Releases.Remove(release.Id);
        string folder = Folder(suite, release.Id);
        store.Defer(_ =>
        {
            Paths.Delete(folder);
            return Task.CompletedTask;
        });
        machine.PumpMerges(suite);
    }

    /// <inheritdoc />
    public void Proceed(SuiteState suite, ReleaseData release)
    {
        if (!IsUnderway(release) || release.JobId is not null)
        {
            return;
        }

        if (release.Stage == ReleaseStage.Building)
        {
            Build(suite, release, release.UserId, release.IsRebuilding ? release.Commit : null);
            return;
        }

        ProductData product = suite.Products.Find(release.ProductId)!;
        LineData line = suite.Lines.Find(release.LineId)!;
        AgentUse use = new() { Product = product, Line = line, IsAside = release.Stage != ReleaseStage.Fixing };
        if (agents.Choose(suite, agents.Job(suite, SuiteJobKind.Release, product), use, $"job/{SuiteJobKind.Release}") is not { } choice)
        {
            return;
        }

        bool isFix = release.Stage == ReleaseStage.Fixing;
        JobData job = jobs.Create(isFix ? JobKind.Fix : JobKind.Highlights, choice);
        job.ReleaseId = release.Id;
        job.UserId = release.UserId;
        string guide = briefs.Guide(suite, product, InstructionKind.Release);
        if (isFix)
        {
            job.Instructions = guide.Length > 0 ? $"{briefs.Instructions(suite, line)}\n\n## Instructions for releasing\n{guide}" : briefs.Instructions(suite, line);
            job.Prompt = $"Before version {release.Version} of {product.Name} is released, its Check action (see actions.json) must pass, and it failed. Find out why and fix it in {product.FolderName}/. Do not weaken the check unless the check itself is wrong. The end of its output:\n\n{release.Problem}";
        }
        else
        {
            string titles = string.Join('\n', Titles(suite, release).Select(title => $"- {title}"));
            job.Instructions = guide;
            job.Prompt = $"Write a short high-level bulleted summary, for its users, of what is new in this release of {product.Name}, from the titles of its changes. Reply with the bullets only, each line starting with \"- \".\n\n{titles}";
        }

        release.JobId = job.Id;
        release.State = RunState.Running;
        jobs.Submit(suite, job);
    }

    /// <inheritdoc />
    public void Completed(SuiteState suite, JobData job, string text, string? commit)
    {
        suite.Jobs.Remove(job.Id);
        if (Of(suite, job) is not { } release)
        {
            return;
        }

        release.JobId = null;
        release.State = RunState.Waiting;
        if (job.Kind == JobKind.Highlights)
        {
            release.Highlights = text.Length > 0 ? text : string.Join('\n', Titles(suite, release).Select(title => $"- {title}"));
        }
        else if (commit is null || commit == (release.FixCommit ?? release.FixHead))
        {
            Fail(suite, release, $"The check failed and the AI altered nothing.\n{release.Problem}");
            return;
        }
        else
        {
            release.FixCommit = commit;
            release.Fixes++;
            release.Said.Add(text);
        }

        release.Stage = ReleaseStage.Building;
        Proceed(suite, release);
    }

    /// <inheritdoc />
    public void Failed(SuiteState suite, JobData job, string error)
    {
        suite.Jobs.Remove(job.Id);
        if (Of(suite, job) is not { } release)
        {
            return;
        }

        release.JobId = null;
        if (job.Kind == JobKind.Highlights)
        {
            // A release is not lost for want of a summary.
            Print(release, $"The summary could not be written: {error}\n");
            release.Highlights = string.Join('\n', Titles(suite, release).Select(title => $"- {title}"));
            release.State = RunState.Waiting;
            release.Stage = ReleaseStage.Building;
            Proceed(suite, release);
            return;
        }

        Fail(suite, release, $"The check failed and the AI could not fix it. {error}\n{release.Problem}");
    }

    /// <inheritdoc />
    public void CutOff(SuiteState suite, JobData job)
    {
        jobs.Cancel(suite, job);
        if (Of(suite, job) is { } release)
        {
            release.JobId = null;
            release.State = RunState.Waiting;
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
        DropFix(suite, release);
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
        release.Problem = null;
        DropFix(suite, release);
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
        IEnumerable<ReleaseData> taken = suite.Releases.Where(release => release.ProductId == product.Id && (release.IsPublished || IsUnderway(release)));
        if (product.Kind == ProductKind.Rolling)
        {
            DateTimeOffset now = time.GetUtcNow();
            return (now.Year, now.Month, taken.Where(release => release.First == now.Year && release.Second == now.Month).Select(release => release.Third).DefaultIfEmpty(0).Max() + 1);
        }

        return (line.Major ?? 0, line.Minor ?? 0, taken.Where(release => release.LineId == line.Id).Select(release => release.Third).DefaultIfEmpty(-1).Max() + 1);
    }

    private ReleaseData? Of(SuiteState suite, JobData job)
        => suite.Releases.Find(job.ReleaseId) is { } release && release.JobId == job.Id ? release : null;

    private IEnumerable<string> Titles(SuiteState suite, ReleaseData release)
        => release.ChangeIds.Select(suite.Changes.Find).OfType<ChangeData>().Select(change => change.Title);

    // What the AI fixed is kept until the release is made or given up.
    private void DropFix(SuiteState suite, ReleaseData release)
    {
        if (release.FixHead is null && release.RunnerIds.Count == 0)
        {
            return;
        }

        outbox.Add(new DeleteCopy { Suite = suite.Ref, ChangeId = $"fix-{release.Id}" });
        jobs.Drop(suite, release);
        release.RunnerIds.Clear();
        release.FixHead = release.FixCommit = null;
    }

    private void Build(SuiteState suite, ReleaseData release, string userId, string? commit)
    {
        ProductData product = suite.Products.Find(release.ProductId)!;
        LineData line = suite.Lines.Find(release.LineId)!;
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
                Fixed = commit is null ? release.FixCommit : null,
                Head = commit is null ? release.FixHead : null,
                FixChangeId = commit is null && release.FixCommit is not null ? $"fix-{release.Id}" : null,
                Said = string.Join("\n\n", release.Said),
                OutputFolder = Folder(suite, release.Id),
                Credits = people.Contributors([userId]),
            },
            release.JobId);
    }

    private string LineName(ProductData product, LineData line)
        => product.Kind == ProductKind.Rolling ? product.Name : $"{line.Major}.{line.Minor}";
}
