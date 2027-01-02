namespace Markwardt.Portal.Dev;

/// <summary>Runs of actions, which are kept only until a while after they finish; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IActions
{
    /// <summary>Whether a user may run a product's actions: whoever signed in and sees its files.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="userId">The user.</param>
    /// <returns>Whether so.</returns>
    bool MayRun(SuiteState suite, ProductData product, string? userId);

    /// <summary>Whether a user may see a run's output.</summary>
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

    /// <summary>Runs an action.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="action">The action, as the target's files define it.</param>
    /// <param name="userId">The user.</param>
    /// <param name="request">The request.</param>
    /// <returns>The run, and what a runner shows to carry it out.</returns>
    (RunData Run, string Ticket) Run(SuiteState suite, ProductData product, ActionEntry action, string userId, RunAction request);

    /// <summary>The run as a runner gets it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="run">The run.</param>
    /// <returns>The result.</returns>
    RunnerJob ForRunner(SuiteState suite, RunData run);

    /// <summary>Adds to what a run printed.</summary>
    /// <param name="run">The run.</param>
    /// <param name="text">The text.</param>
    void Print(RunData run, string text);

    /// <summary>Ends a run.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="run">The run.</param>
    /// <param name="success">Whether it succeeded.</param>
    /// <param name="error">What went wrong.</param>
    void Finish(SuiteState suite, RunData run, bool success, string? error);

    /// <summary>Forgets the runs that finished a while ago.</summary>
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
/// <param name="lines">The line rules.</param>
/// <param name="access">The permissions.</param>
/// <param name="notifier">The notifications.</param>
/// <param name="time">The clock.</param>
/// <param name="voices">Names people.</param>
internal sealed class Actions(ILineRules lines, IAccess access, INotifier notifier, TimeProvider time, IVoices voices) : IActions
{
    private readonly int outputLimit = 200_000;

    // Long enough to read the output and take the files; no history of runs is kept.
    private readonly TimeSpan kept = TimeSpan.FromHours(1);

    /// <inheritdoc />
    public bool MayRun(SuiteState suite, ProductData product, string? userId)
        => userId is not null && access.Has(suite.Data, userId, PermissionKeys.SeeFiles, product);

    /// <inheritdoc />
    public bool MaySee(SuiteState suite, RunData run, string? userId)
        => suite.Products.Find(run.ProductId) is { } product && MayRun(suite, product, userId);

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
    public (RunData Run, string Ticket) Run(SuiteState suite, ProductData product, ActionEntry action, string userId, RunAction request)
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

        // It is handed to the runner of the computer it was asked on, which shows this to take it.
        string id = Ids.New();
        string ticket = $"run.{suite.Id}.{id}.{Ids.Secret()}";
        RunData run = new()
        {
            Id = id,
            ProductId = product.Id,
            ActionName = action.Name,
            Script = action.Script,
            UserId = userId,
            Target = target.Name,
            Time = time.GetUtcNow(),
            State = RunState.Waiting,
            TicketHash = Ids.Hash(ticket),
            LineId = target.Line.Id,
            ReleaseId = target.Release?.Id,
            ChangeId = request.ChangeId,
            IsClean = request.IsClean,
        };
        suite.Runs.Add(run);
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
            ChangeId = run.ChangeId,
            CheckpointTime = suite.Changes.Find(run.ChangeId)?.CheckpointTime,
        };
    }

    /// <inheritdoc />
    public void Print(RunData run, string text)
    {
        run.PrintedAt = time.GetUtcNow();
        if (run.Output.Length < outputLimit)
        {
            run.Output += text;
        }
    }

    /// <inheritdoc />
    public void Finish(SuiteState suite, RunData run, bool success, string? error)
    {
        End(run, success, error);
        Notify(suite, run, success);
    }

    /// <inheritdoc />
    public bool MayStop(SuiteState suite, RunData run, string? userId)
        => run.State is RunState.Waiting or RunState.Running && userId is not null && suite.Products.Find(run.ProductId) is { } product
            && (run.UserId == userId ? MayRun(suite, product, userId) : access.RoleOf(suite.Data, userId, product) >= Role.Manager);

    /// <inheritdoc />
    public void Stop(SuiteState suite, RunData run, string userId)
    {
        // The run's runner is refused from now on, which is how it hears of it.
        End(run, false, $"Stopped by {voices.Mark(userId)}.");
        if (run.UserId != userId)
        {
            Notify(suite, run, false);
        }
    }

    /// <inheritdoc />
    public void Sweep(SuiteState suite)
    {
        DateTimeOffset before = time.GetUtcNow() - kept;
        foreach (RunData old in suite.Runs.Where(run => run.State is RunState.Succeeded or RunState.Failed && (run.Ended ?? run.Time) < before).ToList())
        {
            suite.Runs.Remove(old.Id);
            notifier.Withdraw($"run:{old.Id}");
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

    private void Notify(SuiteState suite, RunData run, bool success)
        => notifier.Tell(suite, new() { Kind = NoticeKinds.Started, Thing = $"run:{run.Id}", Title = $"{run.ActionName} on {run.Target}", Text = success ? "The run succeeded" : "The run failed", Path = $"_/runs/{run.Id}" }, [run.UserId]);

    // What a run on the line is said to be on.
    private string LineName(ProductData product, LineData line)
        => product.Kind == ProductKind.Rolling ? product.Name : $"{line.Major}.{line.Minor}";
}
