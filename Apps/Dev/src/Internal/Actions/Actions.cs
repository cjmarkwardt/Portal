namespace Markwardt.Portal.Dev;

/// <summary>Runs of actions; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IActions
{
    /// <summary>Whether a user may run an action.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="action">The action.</param>
    /// <param name="userId">The user.</param>
    /// <returns>Whether so.</returns>
    bool MayRun(SuiteState suite, ProductData product, ActionData action, string? userId);

    /// <summary>Whether a user may see a run's output and files.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="run">The run.</param>
    /// <param name="userId">The user.</param>
    /// <returns>Whether so.</returns>
    bool MaySee(SuiteState suite, RunData run, string? userId);

    /// <summary>The folder files a run handed back are in.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="runId">The run.</param>
    /// <returns>The result.</returns>
    string Folder(SuiteState suite, string runId);

    /// <summary>Runs an action.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="action">The action.</param>
    /// <param name="product">The product.</param>
    /// <param name="userId">The user.</param>
    /// <param name="request">The request.</param>
    /// <returns>The result.</returns>
    RunData Run(SuiteState suite, ActionData action, ProductData product, string userId, RunAction request);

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
internal sealed class Actions(IOutbox outbox, IBriefs briefs, ILineRules lines, IReleases releases, IAccess access, INotifier notifier, IStore store, TimeProvider time) : IActions
{
    private readonly int outputLimit = 200_000;

    /// <inheritdoc />
    public bool MayRun(SuiteState suite, ProductData product, ActionData action, string? userId)
        => action.Kind == ActionKind.Custom && userId is not null && access.Has(suite.Data, userId, PermissionKeys.Action + action.Id, product);

    /// <inheritdoc />
    public bool MaySee(SuiteState suite, RunData run, string? userId)
    {
        ProductData product = suite.Products.Find(run.ProductId)!;
        return userId is not null
            && (access.Has(suite.Data, userId, PermissionKeys.SeeFiles, product)
                || product.Actions.Any(action => action.Id == run.ActionId && MayRun(suite, product, action, userId))
                || (run.IsReleaseRun && access.Has(suite.Data, userId, PermissionKeys.ManageReleases, product)));
    }

    /// <inheritdoc />
    public string Folder(SuiteState suite, string runId)
        => Path.Combine(suite.Location, "runs", runId);

    /// <inheritdoc />
    public RunData Run(SuiteState suite, ActionData action, ProductData product, string userId, RunAction request)
    {
        if (product.State == LifeState.Retired || suite.Data.State == LifeState.Retired)
        {
            throw new DevException("It is retired.");
        }

        if (new[] { request.LineId, request.ReleaseId, request.ChangeId }.Count(id => id is not null) != 1)
        {
            throw new DevException("Run it on a line, a release or a change.");
        }

        LineData line;
        string target;
        ReleaseData? release = null;
        if (request.ReleaseId is not null)
        {
            release = suite.Releases.Find(request.ReleaseId) is { IsPublished: true } found && found.ProductId == product.Id ? found : throw DevException.Missing("The release");
            line = suite.Lines.Find(release.LineId)!;
            target = release.Version;
        }
        else if (request.ChangeId is not null)
        {
            ChangeData change = suite.Changes.Find(request.ChangeId) is { } found && found.ProductId == product.Id ? found : throw DevException.Missing("The change");
            if (!change.HasCopy || change.State is ChangeState.Merged or ChangeState.Released)
            {
                throw new DevException("Actions run on the checkpoint of a change not yet merged.");
            }

            line = suite.Lines.Find(change.LineId)!;
            target = $"#{change.Number} {change.Title}";
        }
        else
        {
            line = suite.Lines.Find(request.LineId) is { } found && found.ProductId == product.Id ? found : throw DevException.Missing("The line");
            target = product.Kind == ProductKind.Rolling ? product.Name : $"{line.Major}.{line.Minor}";
        }

        ComputerData? computer = null;
        if (!action.IsRemote)
        {
            computer = store.Global.Computers.Find(request.ComputerId) is { } own && own.UserId == userId ? own : throw new DevException("Choose one of your computers.");
        }

        RunData run = new()
        {
            Id = Ids.New(),
            ProductId = product.Id,
            ActionId = action.Id,
            ActionName = action.Name,
            UserId = userId,
            Target = target,
            IsRemote = action.IsRemote,
            IsReleaseRun = release is not null,
            Time = time.GetUtcNow(),
            State = RunState.Waiting,
            ComputerId = computer?.Id,
            LineId = line.Id,
            ReleaseId = release?.Id,
            ChangeId = request.ChangeId,
        };
        suite.Runs.Add(run);
        foreach (RunData old in suite.Runs.Where(item => item.ProductId == product.Id && item.State is RunState.Succeeded or RunState.Failed)
            .OrderByDescending(item => item.Time).Skip(100).ToList())
        {
            suite.Runs.Remove(old.Id);
            string folder = Folder(suite, old.Id);
            store.Defer(_ =>
            {
                Paths.Delete(folder);
                return Task.CompletedTask;
            });
        }

        if (action.IsRemote)
        {
            ProductSource source = briefs.Source(suite, line);
            Dictionary<string, string> secrets = request.ChangeId is null
                ? product.Secrets.Where(secret => secret.ActionIds.Contains(action.Id)).ToDictionary(secret => secret.Name, secret => secret.Value)
                : [];
            Directory.CreateDirectory(Folder(suite, run.Id));
            outbox.Add(
                new RunScript
                {
                    JobId = run.Id,
                    Suite = suite.Ref,
                    Product = source,
                    Tree = new() { ProductId = product.Id, LineId = request.LineId, ChangeId = request.ChangeId, Commit = release?.Commit },
                    Uses = Uses(suite, line, release),
                    Script = action.Script,
                    SetupScript = product.Actions.FirstOrDefault(item => item.Kind == ActionKind.Setup)?.Script,
                    LineName = product.Kind == ProductKind.Rolling ? product.Name : $"{line.Major}.{line.Minor}",
                    Version = release?.Version,
                    Secrets = secrets,
                    OutputFolder = Folder(suite, run.Id),
                },
                run.Id);
        }

        return run;
    }

    /// <inheritdoc />
    public RunnerJob ForRunner(SuiteState suite, RunData run)
    {
        ProductData product = suite.Products.Find(run.ProductId)!;
        LineData line = suite.Lines.Find(run.LineId)!;
        ActionData action = product.Actions.First(item => item.Id == run.ActionId);
        return new()
        {
            Id = run.Id,
            Kind = RunnerJobKind.Action,
            SuiteId = suite.Id,
            ProductId = product.Id,
            ProductName = product.Name,
            LineName = product.Kind == ProductKind.Rolling ? product.Name : $"{line.Major}.{line.Minor}",
            Version = suite.Releases.Find(run.ReleaseId)?.Version,
            CopyKey = run.ChangeId is null ? $"line-{line.Id}" : $"change-{run.ChangeId}",
            Products = [product.Name, .. lines.Closure(suite, line).Select(used => suite.Products.Find(used.ProductId)!.Name)],
            Script = action.Script,
        };
    }

    /// <inheritdoc />
    public void Handle(SuiteState suite, RunData run, WorkerEvent item)
    {
        switch (item.Kind)
        {
            case WorkerEventKind.Started:
                run.State = RunState.Running;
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
        if (error is not null)
        {
            Print(run, $"\n{error}\n");
        }

        run.State = success ? RunState.Succeeded : RunState.Failed;
        notifier.Notify([run.UserId], $"{run.ActionName} on {run.Target}", success ? "The run succeeded" : "The run failed", $"runs/{run.Id}");
    }

    /// <summary>What a line uses, at the releases when run on a release.</summary>
    private IReadOnlyList<ProductSource> Uses(SuiteState suite, LineData line, ReleaseData? release)
        => release is null
            ? briefs.Uses(suite, line)
            : [.. release.BuiltAgainst.Select(suite.Releases.Find).OfType<ReleaseData>().Select(used => new ProductSource
            {
                ProductId = used.ProductId,
                Name = suite.Products.Find(used.ProductId)!.Name,
                LineId = used.LineId,
                Commit = used.Commit,
                ReleaseFolder = releases.Folder(suite, used.Id),
            })];

    private void Print(RunData run, string text)
    {
        if (run.Output.Length < outputLimit)
        {
            run.Output += text;
        }
    }
}
