namespace Markwardt.Portal.Dev;

/// <summary>Runs of actions, which are kept only until a while after they finish; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IActions
{
    /// <summary>Whether a user may run a product's actions: whoever signed in and sees its files, and on the server only from developer up.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="userId">The user.</param>
    /// <param name="isRemote">Whether the action runs on the server.</param>
    /// <returns>Whether so.</returns>
    bool MayRun(SuiteState suite, ProductData product, string? userId, bool isRemote = false);

    /// <summary>Whether a user may see a run's output and files.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="run">The run.</param>
    /// <param name="userId">The user.</param>
    /// <returns>Whether so.</returns>
    bool MaySee(SuiteState suite, RunData run, string? userId);

    /// <summary>What a line, a release or a change's checkpoint stands for.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="releaseId">The release.</param>
    /// <param name="changeId">The change.</param>
    /// <returns>The target.</returns>
    /// <exception cref="DevException">Not exactly one of them is named, or it cannot be run on.</exception>
    ActionTarget Target(SuiteState suite, ProductData product, string? lineId, string? releaseId, string? changeId);

    /// <summary>The folder files a run handed back are in.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="runId">The run.</param>
    /// <returns>The result.</returns>
    string Folder(SuiteState suite, string runId);

    /// <summary>Runs an action.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="action">The action, as the target's files define it.</param>
    /// <param name="userId">The user.</param>
    /// <param name="request">The request.</param>
    /// <returns>The run, and for a local one what a runner shows to carry it out.</returns>
    (RunData Run, string? Ticket) Run(SuiteState suite, ProductData product, ActionEntry action, string userId, RunAction request);

    /// <summary>The run as a runner gets it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="run">The run.</param>
    /// <returns>The result.</returns>
    RunnerJob ForRunner(SuiteState suite, RunData run);

    /// <summary>Takes in what the worker says of a run.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="run">The run.</param>
    /// <param name="item">What the worker reported.</param>
    void Handle(SuiteState suite, RunData run, WorkerEvent item);

    /// <summary>Ends a run.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="run">The run.</param>
    /// <param name="success">Whether it succeeded.</param>
    /// <param name="error">What went wrong.</param>
    void Finish(SuiteState suite, RunData run, bool success, string? error);

    /// <summary>Forgets the runs that finished a while ago, with their files.</summary>
    /// <param name="suite">The suite.</param>
    void Sweep(SuiteState suite);

    /// <summary>Gets whether a user may stop a run: whoever started it, or a manager.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="run">The run.</param>
    /// <param name="userId">The user.</param>
    /// <returns>Whether the run is still going and the user may stop it.</returns>
    bool MayStop(SuiteState suite, RunData run, string? userId);

    /// <summary>Stops a run that has not ended.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="run">The run.</param>
    /// <param name="userId">Who stops it.</param>
    void Stop(SuiteState suite, RunData run, string userId);
}

/// <inheritdoc />
/// <param name="outbox">The requests to the worker.</param>
/// <param name="briefs">What is run on.</param>
/// <param name="lines">The line rules.</param>
/// <param name="releases">The releases.</param>
/// <param name="access">The permissions.</param>
/// <param name="notifier">The notifications.</param>
/// <param name="store">The state.</param>
/// <param name="time">The clock.</param>
/// <param name="people">The names of users.</param>
internal sealed class Actions(IOutbox outbox, IBriefs briefs, ILineRules lines, IReleases releases, IAccess access, INotifier notifier, IStore store, TimeProvider time, IPeople people) : IActions
{
    private readonly int outputLimit = 200_000;

    // Long enough to read the output and take the files; no history of runs is kept.
    private readonly TimeSpan kept = TimeSpan.FromHours(1);

    /// <inheritdoc />
    public bool MayRun(SuiteState suite, ProductData product, string? userId, bool isRemote = false)
        => userId is not null && access.Has(suite.Data, userId, isRemote ? PermissionKeys.RunOnServer : PermissionKeys.SeeFiles, product);

    /// <inheritdoc />
    public bool MaySee(SuiteState suite, RunData run, string? userId)
        => suite.Products.Find(run.ProductId) is { } product && MayRun(suite, product, userId, run.IsRemote);

    /// <inheritdoc />
    public ActionTarget Target(SuiteState suite, ProductData product, string? lineId, string? releaseId, string? changeId)
    {
        if (new[] { lineId, releaseId, changeId }.Count(id => id is not null) != 1)
        {
            throw new DevException("Run it on a line, a release or a change.");
        }

        if (releaseId is not null)
        {
            ReleaseData release = suite.Releases.Find(releaseId) is { IsPublished: true } found && found.ProductId == product.Id ? found : throw DevException.Missing("The release");
            return new() { Line = suite.Lines.Find(release.LineId)!, Release = release, Name = release.Version, Tree = new() { ProductId = product.Id, Commit = release.Commit } };
        }

        if (changeId is not null)
        {
            ChangeData change = suite.Changes.Find(changeId) is { } found && found.ProductId == product.Id ? found : throw DevException.Missing("The change");
            if (!change.HasCopy || change.State is ChangeState.Merged or ChangeState.Released)
            {
                throw new DevException("Actions run on the checkpoint of a change not yet merged.");
            }

            return new() { Line = suite.Lines.Find(change.LineId)!, Name = $"#{change.Number} {change.Title}", Tree = new() { ProductId = product.Id, ChangeId = change.Id } };
        }

        LineData line = suite.Lines.Find(lineId) is { } own && own.ProductId == product.Id ? own : throw DevException.Missing("The line");
        return new() { Line = line, Name = LineName(product, line), Tree = new() { ProductId = product.Id, LineId = line.Id } };
    }

    /// <inheritdoc />
    public string Folder(SuiteState suite, string runId)
        => Path.Combine(suite.Location, "runs", runId);

    /// <inheritdoc />
    public (RunData Run, string? Ticket) Run(SuiteState suite, ProductData product, ActionEntry action, string userId, RunAction request)
    {
        if (product.State == LifeState.Retired || suite.Data.State == LifeState.Retired)
        {
            throw new DevException("It is retired.");
        }

        ActionTarget target = Target(suite, product, request.LineId, request.ReleaseId, request.ChangeId);
        if (target.Line.State == LifeState.Retired)
        {
            throw new DevException("It is retired.");
        }

        // A local run is handed to the runner of the computer it was asked on, which shows this to take it.
        string id = Ids.New();
        string? ticket = action.IsRemote ? null : $"run.{suite.Id}.{id}.{Ids.Secret()}";
        RunData run = new()
        {
            Id = id,
            ProductId = product.Id,
            ActionName = action.Name,
            Script = action.Script,
            UserId = userId,
            Target = target.Name,
            IsRemote = action.IsRemote,
            Time = time.GetUtcNow(),
            State = RunState.Waiting,
            TicketHash = ticket is null ? null : Ids.Hash(ticket),
            LineId = target.Line.Id,
            ReleaseId = target.Release?.Id,
            ChangeId = request.ChangeId,
            IsClean = request.IsClean && ticket is not null,
        };
        suite.Runs.Add(run);

        if (action.IsRemote)
        {
            // What is not merged is given no secrets.
            Dictionary<string, string> secrets = request.ChangeId is null
                ? product.Secrets.Where(secret => secret.Value.Length > 0 && secret.Actions.Contains(action.Name, StringComparer.OrdinalIgnoreCase)).ToDictionary(secret => secret.Name, secret => secret.Value)
                : [];
            Directory.CreateDirectory(Folder(suite, run.Id));
            outbox.Add(
                new RunScript
                {
                    JobId = run.Id,
                    Suite = suite.Ref,
                    Product = briefs.Source(suite, target.Line),
                    Tree = target.Tree,
                    Uses = Uses(suite, target.Line, target.Release),
                    Script = action.Script,
                    Version = target.Release?.Version,
                    Secrets = secrets,
                    OutputFolder = Folder(suite, run.Id),
                },
                run.Id);
        }

        return (run, ticket);
    }

    /// <inheritdoc />
    public RunnerJob ForRunner(SuiteState suite, RunData run)
    {
        ProductData product = suite.Products.Find(run.ProductId)!;
        LineData line = suite.Lines.Find(run.LineId)!;
        return new()
        {
            Id = run.Id,
            Kind = RunnerJobKind.Action,
            SuiteId = suite.Id,
            ProductId = product.Id,
            ProductFolder = product.FolderName,
            Version = suite.Releases.Find(run.ReleaseId)?.Version,
            // Lines, releases and changes of a line share folders, so that what one built serves the next.
            CopyKey = $"line-{line.Id}",
            Folders = [product.FolderName, .. lines.Closure(suite, line).Select(used => suite.Products.Find(used.ProductId)!.FolderName)],
            Script = run.Script,
            IsClean = run.IsClean,
        };
    }

    /// <inheritdoc />
    public void Handle(SuiteState suite, RunData run, WorkerEvent item)
    {
        switch (item.Kind)
        {
            case WorkerEventKind.Started:
                run.State = RunState.Running;
                run.PrintedAt = time.GetUtcNow();
                break;
            case WorkerEventKind.Step:
                run.State = RunState.Running;
                run.Activity = item.Text;
                run.PrintedAt = time.GetUtcNow();
                break;
            case WorkerEventKind.Output:
                Print(run, item.Text);
                break;
            case WorkerEventKind.Status:
                Print(run, item.Text + "\n");
                break;
            case WorkerEventKind.Failed:
                Finish(suite, run, false, item.Text);
                break;
            case WorkerEventKind.Finished:
                string folder = Folder(suite, run.Id);
                run.Files = [.. item.Files.Where(file => file.Name == Path.GetFileName(file.Name) && File.Exists(Path.Combine(folder, file.Name)))];
                Finish(suite, run, item.Success, item.Text.Length > 0 && !item.Success ? item.Text : null);
                break;
            default:
                break;
        }
    }

    /// <inheritdoc />
    public void Finish(SuiteState suite, RunData run, bool success, string? error)
    {
        End(run, success, error);
        Notify(run, success);
    }

    /// <inheritdoc />
    public bool MayStop(SuiteState suite, RunData run, string? userId)
        => run.State is RunState.Waiting or RunState.Running && userId is not null && suite.Products.Find(run.ProductId) is { } product
            && (run.UserId == userId ? MayRun(suite, product, userId, run.IsRemote) : access.RoleOf(suite.Data, userId, product) >= Role.Manager);

    /// <inheritdoc />
    public void Stop(SuiteState suite, RunData run, string userId)
    {
        if (run.IsRemote && !outbox.Withdraw(run.Id))
        {
            outbox.Add(new CancelJob { JobId = run.Id });
        }

        // A local run's runner is refused from now on, which is how it hears of it.
        End(run, false, $"Stopped by {people.Person(userId).Name}.");
        if (run.UserId != userId)
        {
            Notify(run, false);
        }
    }

    /// <inheritdoc />
    public void Sweep(SuiteState suite)
    {
        DateTimeOffset before = time.GetUtcNow() - kept;
        foreach (RunData old in suite.Runs.Where(run => run.State is RunState.Succeeded or RunState.Failed && (run.Ended ?? run.Time) < before).ToList())
        {
            suite.Runs.Remove(old.Id);
            string folder = Folder(suite, old.Id);
            store.Defer(_ =>
            {
                Paths.Delete(folder);
                return Task.CompletedTask;
            });
        }
    }

    private void End(RunData run, bool success, string? error)
    {
        run.Problem = error;
        run.Activity = null;
        run.Progress = null;
        run.State = success ? RunState.Succeeded : RunState.Failed;
        run.Ended = time.GetUtcNow();
    }

    private void Notify(RunData run, bool success)
        => notifier.Notify([run.UserId], $"{run.ActionName} on {run.Target}", success ? "The run succeeded" : "The run failed", $"runs/{run.Id}");

    // What a run on the line is said to be on.
    private string LineName(ProductData product, LineData line)
        => product.Kind == ProductKind.Rolling ? product.Name : $"{line.Major}.{line.Minor}";

    /// <summary>What a line uses, at the releases when run on a release.</summary>
    private IReadOnlyList<ProductSource> Uses(SuiteState suite, LineData line, ReleaseData? release)
        => release is null
            ? briefs.Uses(suite, line)
            : [.. release.BuiltAgainst.Select(suite.Releases.Find).OfType<ReleaseData>().Select(used => new ProductSource
            {
                ProductId = used.ProductId,
                Name = suite.Products.Find(used.ProductId)!.FolderName,
                LineId = used.LineId,
                Commit = used.Commit,
                ReleaseFolder = releases.Folder(suite, used.Id),
            })];

    private void Print(RunData run, string text)
    {
        run.PrintedAt = time.GetUtcNow();
        if (run.Output.Length < outputLimit)
        {
            run.Output += text;
        }
    }
}
