namespace Markwardt.Portal.Dev;

/// <summary>
/// Cycles, which users know as missions: each has its planner pick what its changes do and keeps them going; only
/// within <see cref="IStore.Run{T}" />. What it has done is part of one saved step each time, so that a restart neither
/// makes a pick twice nor loses one.
/// </summary>
internal interface ICycles
{
    /// <summary>What a cycle did and is at.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cycle">The cycle.</param>
    /// <returns>It, made when there is none yet.</returns>
    CycleRunData Run(SuiteState suite, CycleData cycle);

    /// <summary>A cycle with its product.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cycleId">The cycle.</param>
    /// <returns>It, or null where it was removed.</returns>
    (ProductData Product, CycleData Cycle)? Find(SuiteState suite, string? cycleId);

    /// <summary>The planner's chat of a cycle.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cycle">The cycle.</param>
    /// <returns>It, made when there is none yet.</returns>
    ChatData Planner(SuiteState suite, CycleData cycle);

    /// <summary>The shared agents a cycle runs on: its own, or else the default ones.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="cycle">The cycle.</param>
    /// <returns>The groups that take turns and fall back, none when there is no shared agent.</returns>
    IReadOnlyList<IReadOnlyList<string>> AgentsOf(SuiteState suite, ProductData product, CycleData cycle);

    /// <summary>Whether a cycle is running or waiting.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="cycle">The cycle.</param>
    /// <returns>Whether so.</returns>
    bool IsActive(SuiteState suite, ProductData product, CycleData cycle);

    /// <summary>Where a cycle stands.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="cycle">The cycle.</param>
    /// <returns>Its state and counts.</returns>
    CycleStanding Standing(SuiteState suite, ProductData product, CycleData cycle);

    /// <summary>Where a cycle counts one of its changes.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <returns>The status.</returns>
    CycleChangeStatus Status(SuiteState suite, ChangeData change);

    /// <summary>Does what is due for a cycle: answers, brings the brief up to date, picks, and tells Hosts when it stopped.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="cycle">The cycle.</param>
    void Tick(SuiteState suite, ProductData product, CycleData cycle);

    /// <summary>Says something to the planner, which answers once something can.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="cycle">The cycle.</param>
    /// <param name="entry">What is said, or null to have what was not answered answered.</param>
    void Ask(SuiteState suite, ProductData product, CycleData cycle, ChatEntryData? entry);

    /// <summary>Takes in how a job of a planner held.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    /// <param name="answer">The answer, or null for none.</param>
    /// <param name="problem">Why there is none.</param>
    /// <param name="isPassing">Whether it was cut off, such as by a limit, rather than failed.</param>
    void Ended(SuiteState suite, JobData job, string? answer, string? problem, bool isPassing = false);

    /// <summary>Gives up what the planner is picking, such as since its line is another now.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="cycle">The cycle.</param>
    void Halt(SuiteState suite, CycleData cycle);

    /// <summary>Has a paused or stopped cycle go on.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="cycle">The cycle.</param>
    void Resume(SuiteState suite, ProductData product, CycleData cycle);

    /// <summary>Removes a cycle with its planner and discussion. Its changes stay, and keep its name.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="cycle">The cycle.</param>
    void Remove(SuiteState suite, ProductData product, CycleData cycle);

    /// <summary>Keeps with a cycle what became of a change that is about to be deleted.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    void Leave(SuiteState suite, ChangeData change);

    /// <summary>Takes out what someone wrote, before the same is done to the chats.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">Who.</param>
    void Strip(SuiteState suite, string userId);
}

/// <inheritdoc />
/// <param name="agents">The agents.</param>
/// <param name="access">The permissions.</param>
/// <param name="jobs">The jobs.</param>
/// <param name="chats">Has the planner answer.</param>
/// <param name="texts">Words what the planner is asked.</param>
/// <param name="machine">The change states.</param>
/// <param name="changes">Makes changes.</param>
/// <param name="notifier">Tells Hosts.</param>
/// <param name="voices">How people are marked.</param>
/// <param name="time">The clock.</param>
internal sealed class Cycles(IAgents agents, IAccess access, IJobs jobs, ISideChats chats, ICycleTexts texts, IChangeMachine machine, IChangeFactory changes, INotifier notifier, IVoices voices, TimeProvider time) : ICycles
{
    private readonly int mostFailures = 3;
    private readonly int mostSaid = 40_000;
    private readonly TimeSpan firstDelay = TimeSpan.FromMinutes(1);
    private readonly TimeSpan longestDelay = TimeSpan.FromHours(1);
    private readonly string waits = "Waiting: ";

    /// <inheritdoc />
    public CycleRunData Run(SuiteState suite, CycleData cycle)
        => suite.CycleRuns.Find(cycle.Id) ?? suite.CycleRuns.Add(new() { Id = cycle.Id, ProductId = suite.Lines.Find(cycle.LineId)?.ProductId ?? "" });

    /// <inheritdoc />
    public (ProductData Product, CycleData Cycle)? Find(SuiteState suite, string? cycleId)
        => cycleId is not null && suite.Products.FirstOrDefault(product => product.Cycles.Any(cycle => cycle.Id == cycleId)) is { } product
            ? (product, product.Cycles.First(cycle => cycle.Id == cycleId))
            : null;

    /// <inheritdoc />
    public ChatData Planner(SuiteState suite, CycleData cycle)
        => suite.Chats.Find(cycle.Id) ?? suite.Chats.Add(new() { Id = cycle.Id, CycleId = cycle.Id, LineId = cycle.LineId, IsShared = true });

    /// <inheritdoc />
    public IReadOnlyList<IReadOnlyList<string>> AgentsOf(SuiteState suite, ProductData product, CycleData cycle)
    {
        IReadOnlyList<IReadOnlyList<string>> Shared(IEnumerable<IReadOnlyList<string>> groups)
            => [.. groups.Select(group => (IReadOnlyList<string>)[.. group.Where(agentId => agents.IsOpen(suite, agentId))]).Where(group => group.Count > 0)];

        return Shared(cycle.AgentIds) is { Count: > 0 } own ? own : Shared(agents.For(suite, DefaultUse.Missions, product));
    }

    /// <inheritdoc />
    public bool IsActive(SuiteState suite, ProductData product, CycleData cycle)
        => Held(suite, product, cycle) is null;

    /// <inheritdoc />
    public CycleStanding Standing(SuiteState suite, ProductData product, CycleData cycle)
    {
        CycleCounts counts = Count(suite, cycle);
        if (Held(suite, product, cycle) is { } held)
        {
            return new() { State = held.State, Why = held.Why, Counts = counts };
        }

        CycleRunData run = Run(suite, cycle);
        int missing = Math.Max(0, cycle.AtOnce - counts.Working);
        int unmerged = Math.Max(0, (cycle.MaxUnmerged ?? int.MaxValue) - counts.Unmerged);
        int room = Math.Min(Math.Min(missing, unmerged), Math.Max(0, (cycle.MaxRuns ?? int.MaxValue) - cycle.Runs));
        DateTimeOffset now = time.GetUtcNow();
        DateTimeOffset due = cycle.LastStart?.AddMinutes(cycle.IntervalMinutes) ?? now;
        due = due > now ? due : now;
        DateTimeOffset? retry = run.RetryAt > now ? run.RetryAt : null;
        bool isPicking = suite.Jobs.Find(run.PickJobId) is not null;
        bool isAsked = Said(suite, cycle, run).Count > 0 ? suite.Jobs.Find(run.BriefJobId) is null : room > 0 && due <= now && !isPicking;
        string? why = missing > 0 && unmerged == 0 ? $"{cycle.MaxUnmerged} of its changes are not merged"
            : retry is not null ? run.Problem
            : isAsked || run.IsAnswerDue ? Unavailable(suite, product, cycle)
            : null;
        return new()
        {
            State = why is null ? CycleState.Running : CycleState.Waiting,
            Why = why,
            Counts = counts,
            Room = room,
            NextPick = room == 0 || isPicking ? null : retry > due ? retry : due,
        };
    }

    /// <inheritdoc />
    public CycleChangeStatus Status(SuiteState suite, ChangeData change)
        => change.State switch
        {
            ChangeState.Working or ChangeState.Merging => CycleChangeStatus.Working,
            ChangeState.Merged or ChangeState.Released => CycleChangeStatus.Merged,
            ChangeState.Cancelled => CycleChangeStatus.Gone,
            ChangeState.Failed => CycleChangeStatus.Stuck,

            // Without a pause it is between one piece of work and the next. An agent that is gone never becomes available.
            ChangeState.Paused => change.Pause is null or { IsMaintenance: true } || (change.Pause.IsLimit && agents.Find(suite, agents.Of(suite, change)) is not null)
                ? CycleChangeStatus.Working
                : CycleChangeStatus.Stuck,
            _ => CycleChangeStatus.NeedsYou,
        };

    /// <inheritdoc />
    public void Tick(SuiteState suite, ProductData product, CycleData cycle)
    {
        CycleRunData run = Run(suite, cycle);
        Lost(suite, cycle, run);
        CycleStanding standing = Standing(suite, product, cycle);
        Tell(suite, product, cycle, run);
        if (run.IsAnswerDue)
        {
            Answer(suite, product, cycle, run);
        }

        if (standing.State is not (CycleState.Running or CycleState.Waiting))
        {
            Halt(suite, cycle);
            return;
        }

        if (run.RetryAt > time.GetUtcNow())
        {
            return;
        }

        IReadOnlyList<ChatEntryData> said = Said(suite, cycle, run);
        IReadOnlyList<CyclePickData> older = texts.Foldable(suite, run);
        if (run.BriefJobId is null && (said.Count > 0 || older.Count >= texts.MostUnfolded))
        {
            StartBrief(suite, product, cycle, run, said, older);
        }

        // What was said last counts for the next pick, which waits until the brief has it.
        if (run.PickJobId is null && said.Count == 0 && standing.Room > 0 && (cycle.LastStart is not { } last || last.AddMinutes(cycle.IntervalMinutes) <= time.GetUtcNow()))
        {
            StartPick(suite, product, cycle, run, standing.Room);
        }
    }

    /// <inheritdoc />
    public void Ask(SuiteState suite, ProductData product, CycleData cycle, ChatEntryData? entry)
    {
        ChatData chat = Planner(suite, cycle);
        if (chats.IsAnswering(suite, chat))
        {
            throw new DevException("Wait for the answer first.");
        }

        if (entry is not null)
        {
            chat.Entries.Add(entry);
        }

        chat.Problem = null;
        Answer(suite, product, cycle, Run(suite, cycle));
    }

    /// <inheritdoc />
    public void Ended(SuiteState suite, JobData job, string? answer, string? problem, bool isPassing = false)
    {
        suite.Jobs.Remove(job.Id);
        if (Find(suite, job.CycleId) is not { } found)
        {
            return;
        }

        (ProductData product, CycleData cycle) = found;
        CycleRunData run = Run(suite, cycle);
        if (job.Kind == JobKind.Chat)
        {
            if (isPassing && suite.Chats.Find(job.ChatId) is { } chat && chat.JobId == job.Id)
            {
                chat.JobId = null;
                run.IsAnswerDue = true;
                return;
            }

            chats.Ended(suite, job, answer, problem);
            return;
        }

        bool isPick = run.PickJobId == job.Id;
        if (!isPick && run.BriefJobId != job.Id)
        {
            return;
        }

        if (isPick)
        {
            run.PickJobId = null;
        }
        else
        {
            run.BriefJobId = null;
        }

        if (isPassing)
        {
            return;
        }

        if (answer is null)
        {
            Failed(run, problem ?? "The planner did not answer.");
        }
        else if (isPick)
        {
            Picked(suite, product, cycle, run, job, answer);
        }
        else
        {
            Briefed(suite, run, job, answer);
        }
    }

    /// <inheritdoc />
    public void Halt(SuiteState suite, CycleData cycle)
    {
        CycleRunData run = Run(suite, cycle);
        foreach (JobData job in new[] { run.PickJobId, run.BriefJobId }.Select(suite.Jobs.Find).OfType<JobData>())
        {
            jobs.Cancel(suite, job);
        }

        run.PickJobId = null;
        run.BriefJobId = null;
    }

    /// <inheritdoc />
    public void Resume(SuiteState suite, ProductData product, CycleData cycle)
    {
        CycleRunData run = Run(suite, cycle);
        cycle.IsPaused = false;
        cycle.PauseReason = null;
        run.FailedIds.Clear();
        run.Tries = 0;
        run.RetryAt = null;
        run.Problem = null;
        Tell(suite, product, cycle, run);
        if (Held(suite, product, cycle) is { } held)
        {
            throw new DevException($"{held.Why ?? "It has made all of its changes"}.");
        }
    }

    /// <inheritdoc />
    public void Remove(SuiteState suite, ProductData product, CycleData cycle)
    {
        Halt(suite, cycle);
        foreach (ChangeData change in suite.Changes.Where(change => change.CycleId == cycle.Id))
        {
            change.CycleName = cycle.Name;
        }

        chats.Delete(suite, Planner(suite, cycle));
        suite.CycleRuns.Remove(cycle.Id);
        product.Cycles.Remove(cycle);
        foreach (string key in suite.Data.Turns.Keys.Where(key => key.StartsWith(Turns(cycle), StringComparison.Ordinal)).ToList())
        {
            suite.Data.Turns.Remove(key);
        }

        notifier.Withdraw($"cycle:{cycle.Id}");
    }

    /// <inheritdoc />
    public void Leave(SuiteState suite, ChangeData change)
    {
        if (change.CycleId is null || suite.CycleRuns.Find(change.CycleId)?.Picks.FirstOrDefault(pick => pick.ChangeId == change.Id) is not { } pick)
        {
            return;
        }

        pick.Title = change.Title;
        pick.Outcome = change.State == ChangeState.Cancelled ? "cancelled, then deleted" : "deleted";
        pick.Reason = change.CancelReason;
        pick.ReasonById = change.CancelledBy;
    }

    /// <inheritdoc />
    public void Strip(SuiteState suite, string userId)
    {
        string mark = voices.Mark(userId);
        foreach ((ProductData _, CycleData cycle) in suite.Products.Where(product => product.Cycles.Count > 0).SelectMany(product => product.Cycles.Select(cycle => (product, cycle))).ToList())
        {
            CycleRunData run = Run(suite, cycle);
            cycle.PauseReason = cycle.PauseReason?.Contains(mark, StringComparison.Ordinal) == true ? null : cycle.PauseReason;
            HashSet<string> gone = [.. run.Comments.Where(comment => comment.AuthorId == userId).Select(comment => comment.Id)];
            run.Comments.RemoveAll(comment => gone.Contains(comment.Id));
            bool isTold = suite.Changes.Any(change => change.CycleId == cycle.Id && change.CancelledBy == userId);
            foreach (CyclePickData pick in run.Picks.Where(pick => pick.ReasonById == userId))
            {
                pick.Reason = null;
                pick.ReasonById = null;
                isTold = true;
            }

            bool isSaid = Planner(suite, cycle).Entries.Any(entry => entry.AuthorId == userId || entry.Text.Contains(mark, StringComparison.Ordinal) || entry.Quotes.Any(quote => quote.AuthorId == userId));
            if (!isTold && !isSaid)
            {
                continue;
            }

            // What was made from their words is made anew from what is left.
            Halt(suite, cycle);
            if (isSaid)
            {
                run.Brief = null;
                run.BriefUntilId = null;
                run.IsAnswerDue = false;
            }

            if (isTold)
            {
                run.Older = null;
                run.Picks.ForEach(pick => pick.IsFolded = false);
            }
        }
    }

    private string Turns(CycleData cycle)
        => $"cycle/{cycle.Id}";

    private ChatSubject About(SuiteState suite, ProductData product, CycleData cycle)
        => new() { Suite = suite, Product = product, Line = suite.Lines.Find(cycle.LineId)!, Cycle = cycle };

    private AgentUse Use(SuiteState suite, ProductData product, CycleData cycle)
        => new() { Product = product, Line = suite.Lines.Find(cycle.LineId) };

    private Assignment? Planning(SuiteState suite, ProductData product, CycleData cycle)
        => agents.Choose(suite, AgentsOf(suite, product, cycle), Use(suite, product, cycle) with { IsAside = true }, $"{Turns(cycle)}/plan");

    // Why it does not go on by itself, or null while it does. It costs nothing per change, as every card of one asks.
    private (CycleState State, string? Why)? Held(SuiteState suite, ProductData product, CycleData cycle)
    {
        if (cycle.Runs >= cycle.MaxRuns)
        {
            return (CycleState.Finished, null);
        }

        string? stopped = suite.Data.State == LifeState.Retired ? "The suite is retired"
            : product.State == LifeState.Retired ? "The product is retired"
            : suite.Lines.Find(cycle.LineId) is not { State: LifeState.Active } ? "Its line is retired"
            : AgentsOf(suite, product, cycle).Count == 0 ? "It has no shared agent"
            : Run(suite, cycle).FailedIds.Count >= mostFailures ? $"{mostFailures} of its changes failed and none was done in between"
            : null;
        return stopped is not null ? (CycleState.Stopped, stopped)
            : cycle.IsPaused ? (CycleState.Paused, cycle.PauseReason)
            : null;
    }

    private CycleCounts Count(SuiteState suite, CycleData cycle)
    {
        ILookup<CycleChangeStatus, ChangeData> found = suite.Changes.Peek().Where(change => change.CycleId == cycle.Id).ToLookup(change => Status(suite, change));
        return new()
        {
            Working = found[CycleChangeStatus.Working].Count(),
            NeedsYou = found[CycleChangeStatus.NeedsYou].Count(),
            Stuck = found[CycleChangeStatus.Stuck].Count(),
            Merged = found[CycleChangeStatus.Merged].Count(),
        };
    }

    private string? Unavailable(SuiteState suite, ProductData product, CycleData cycle)
    {
        List<string> own = [.. AgentsOf(suite, product, cycle).SelectMany(group => group)];
        AgentUse use = Use(suite, product, cycle) with { IsAside = true };
        if (own.Any(agentId => agents.HasRoom(suite, agentId, use)))
        {
            return null;
        }

        string why = agents.Why(suite, own[0], use);
        why = (why.StartsWith(waits, StringComparison.Ordinal) ? why[waits.Length..] : why).TrimEnd('.');
        return $"{char.ToUpperInvariant(why[0])}{why[1..]}";
    }

    // What was said since the brief was last written, from the first a developer said on; none while it is up to date.
    private IReadOnlyList<ChatEntryData> Said(SuiteState suite, CycleData cycle, CycleRunData run)
    {
        List<ChatEntryData> entries = Planner(suite, cycle).Entries;
        int from = run.BriefUntilId is null ? 0 : entries.FindIndex(entry => entry.Id == run.BriefUntilId) + 1;
        return entries.Skip(from).Any(entry => !entry.IsAnswer) ? [.. entries.Skip(from)] : [];
    }

    // A job that went with its engine or in a restored backup is asked for again.
    private void Lost(SuiteState suite, CycleData cycle, CycleRunData run)
    {
        run.PickJobId = suite.Jobs.Find(run.PickJobId)?.Id;
        run.BriefJobId = suite.Jobs.Find(run.BriefJobId)?.Id;
        ChatData chat = Planner(suite, cycle);
        if (chat.JobId is not null && !chats.IsAnswering(suite, chat))
        {
            chat.JobId = null;
            run.IsAnswerDue = true;
        }
    }

    // Hosts are told once that it stopped for failures, until it no longer is.
    private void Tell(SuiteState suite, ProductData product, CycleData cycle, CycleRunData run)
    {
        bool isStopped = run.FailedIds.Count >= mostFailures && Held(suite, product, cycle) is { State: CycleState.Stopped };
        if (isStopped == run.IsTold)
        {
            return;
        }

        run.IsTold = isStopped;
        if (!isStopped)
        {
            notifier.Withdraw($"cycle:{cycle.Id}");
            return;
        }

        notifier.Tell(
            suite,
            new() { Kind = NoticeKinds.Needs, Thing = $"cycle:{cycle.Id}", Title = $"{product.Name}: {cycle.Name}", Text = $"The mission stopped: {mostFailures} of its changes failed", Path = $"_/missions/{cycle.Id}" },
            suite.Data.Members.Keys.Where(userId => access.Actual(() => access.Has(suite.Data, userId, PermissionKeys.ManageAgents))));
    }

    private void Answer(SuiteState suite, ProductData product, CycleData cycle, CycleRunData run)
    {
        ChatData chat = Planner(suite, cycle);
        if (chat.Entries is not [.., { IsAnswer: false } last])
        {
            run.IsAnswerDue = false;
            return;
        }

        run.IsAnswerDue = true;
        if (product.State != LifeState.Active || suite.Lines.Find(cycle.LineId) is not { State: LifeState.Active } || Planning(suite, product, cycle) is not { } choice)
        {
            return;
        }

        chats.Ask(About(suite, product, cycle), chat, last.AuthorId, choice, texts.Known(suite, run));
        run.IsAnswerDue = false;
    }

    private void StartBrief(SuiteState suite, ProductData product, CycleData cycle, CycleRunData run, IReadOnlyList<ChatEntryData> said, IReadOnlyList<CyclePickData> older)
    {
        if (Planning(suite, product, cycle) is not { } choice)
        {
            return;
        }

        // A long conversation is taken in piece by piece, oldest first.
        List<ChatEntryData> taken = [];
        foreach (ChatEntryData entry in said)
        {
            if (taken.Count > 0 && taken.Append(entry).Sum(item => item.Text.Length + item.Quotes.Sum(quote => quote.Text.Length)) > mostSaid)
            {
                break;
            }

            taken.Add(entry);
        }

        ChatSubject about = About(suite, product, cycle);
        JobData job = Submitted(JobKind.Brief, choice, cycle);
        job.UntilId = taken.LastOrDefault()?.Id;
        job.FoldedIds = [.. older.Select(pick => pick.ChangeId)];
        job.Instructions = texts.BriefInstructions(about);
        job.Prompt = texts.Brief(suite, run, taken, older);
        run.BriefJobId = job.Id;
        jobs.Submit(suite, job);
    }

    private void StartPick(SuiteState suite, ProductData product, CycleData cycle, CycleRunData run, int count)
    {
        if (Planning(suite, product, cycle) is not { } choice)
        {
            return;
        }

        ChatSubject about = About(suite, product, cycle);
        JobData job = Submitted(JobKind.Pick, choice, cycle);
        job.Count = count;
        job.Instructions = texts.PickInstructions(about);
        job.Prompt = texts.Pick(about, run, count);
        run.PickJobId = job.Id;
        jobs.Submit(suite, job);
    }

    private JobData Submitted(JobKind kind, Assignment choice, CycleData cycle)
    {
        JobData job = jobs.Create(kind, choice);
        job.LineId = cycle.LineId;
        job.CycleId = cycle.Id;
        return job;
    }

    private void Failed(CycleRunData run, string problem)
    {
        TimeSpan delay = firstDelay * Math.Pow(2, Math.Min(run.Tries, 10));
        run.Tries++;
        run.RetryAt = time.GetUtcNow() + (delay < longestDelay ? delay : longestDelay);
        run.Problem = problem;
    }

    private void Went(CycleRunData run)
    {
        run.Tries = 0;
        run.RetryAt = null;
        run.Problem = null;
    }

    private void Briefed(SuiteState suite, CycleRunData run, JobData job, string answer)
    {
        (string? brief, string? older) = texts.Briefed(answer);
        if ((job.UntilId is not null && brief is null) || (job.FoldedIds.Count > 0 && older is null))
        {
            Failed(run, "The planner's notes could not be read");
            return;
        }

        Went(run);
        if (job.UntilId is not null)
        {
            run.Brief = brief;
            run.BriefUntilId = job.UntilId;
        }

        if (job.FoldedIds.Count > 0)
        {
            run.Older = older;
            foreach (CyclePickData pick in run.Picks.Where(pick => job.FoldedIds.Contains(pick.ChangeId)))
            {
                pick.IsFolded = true;
            }
        }
    }

    private void Picked(SuiteState suite, ProductData product, CycleData cycle, CycleRunData run, JobData job, string answer)
    {
        CycleStanding standing = Standing(suite, product, cycle);
        if (standing.State is not (CycleState.Running or CycleState.Waiting) || job.LineId != cycle.LineId)
        {
            return;
        }

        if (texts.Picked(answer) is not { } picked)
        {
            Failed(run, "The planner's picks could not be read");
            return;
        }

        Went(run);
        if (picked.Count == 0)
        {
            cycle.IsPaused = true;
            cycle.PauseReason = "The planner found nothing worth doing";
            return;
        }

        // A developer may have taken up a change meanwhile, and settings may be others, so what there is room for is counted anew.
        List<PickedChange> made = [.. picked.Take(Math.Min(job.Count, standing.Room))];
        foreach (PickedChange pick in made)
        {
            Make(suite, product, cycle, run, pick);
        }

        if (made.Count > 0)
        {
            cycle.LastStart = time.GetUtcNow();
        }
    }

    private void Make(SuiteState suite, ProductData product, CycleData cycle, CycleRunData run, PickedChange pick)
    {
        ChangeData change = changes.Create(suite, product, cycle.LineId, "", "", [], "", []);
        change.CycleId = cycle.Id;
        change.CycleName = cycle.Name;
        change.Title = pick.Title;
        change.HasOwnTitle = true;
        change.AutoComplete = cycle.AutoComplete;
        change.AutoCompleteBy = cycle.AutoComplete ? "" : null;
        change.AutoMerge = cycle.AutoMerge;
        change.AutoMergeBy = cycle.AutoMerge ? "" : null;
        change.StatusMinutes = cycle.StatusMinutes;
        change.ConfirmsPrompts = cycle.ConfirmsPrompts;

        // Where nothing has a session free, the change waits for the first agent that can take it at all.
        IReadOnlyList<IReadOnlyList<string>> groups = AgentsOf(suite, product, cycle);
        AgentUse use = Use(suite, product, cycle);
        Assignment? choice = agents.Choose(suite, groups, use, Turns(cycle));
        List<string> all = [.. groups.SelectMany(group => group)];
        change.AgentId = choice?.AgentId ?? all.FirstOrDefault(agentId => agents.IsAvailable(suite, agentId, use)) ?? all[0];
        change.Target = choice is null ? null : new() { EngineId = choice.Leaf.Engine.Id, Model = choice.Leaf.Model, Effort = choice.Leaf.Effort };

        cycle.Runs++;
        run.Picks.Add(new() { ChangeId = change.Id, Number = change.Number, Title = change.Title, Time = time.GetUtcNow() });
        PromptData prompt = new() { Id = Ids.New(), Text = pick.Prompt, IsOfCycle = true, UserId = "", IsFirst = true };
        machine.Prompt(suite, change, prompt, false);
        machine.Title(suite, change, prompt);
    }
}
