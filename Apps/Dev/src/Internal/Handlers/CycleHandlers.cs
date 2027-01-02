namespace Markwardt.Portal.Dev;

/// <summary>
/// Requests about change cycles, which users know as missions. Whoever sees a product's changes sees them; what is done
/// to one, and its planner, are for those who may run AI work.
/// </summary>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="cycles">The cycles.</param>
/// <param name="views">What is shown of them.</param>
/// <param name="chats">The planners' chats.</param>
/// <param name="agents">The agents.</param>
/// <param name="voices">How people are marked.</param>
/// <param name="time">The clock.</param>
internal sealed class CycleHandlers(IGuard guard, IAccess access, ICycles cycles, ICycleViews views, ISideChats chats, IAgents agents, IVoices voices, TimeProvider time) : IHandlers
{
    private readonly int longestName = 100;
    private readonly int mostAsked = 20_000;
    private readonly int mostAtOnce = 100;
    private readonly int mostChanges = 1_000_000;
    private readonly int longestInterval = 525_600;

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<ListCycles, CycleList>(List);
        rpc.Run<GetCycle, CycleView>((request, caller) => views.Page(guard.Cycle(request.CycleId, caller), caller));
        rpc.Run<GetCycleOptions, CycleOptions>((request, caller) =>
        {
            ProductRef item = guard.Product(request.ProductId, caller);
            guard.Require(item.Suite, caller, PermissionKeys.RunAi, item.Product);
            return views.Options(item, caller);
        });
        rpc.Run<SaveCycle, IdResult>(Save);
        rpc.Do<PauseCycle>(Pause);
        rpc.Do<RemoveCycle>((request, caller) =>
        {
            CycleRef item = Editable(request.CycleId, caller, request.ProductId);
            cycles.Remove(item.Suite, item.Product, item.Cycle);
        });
        rpc.Do<AskPlanner>(Ask);
        rpc.Do<RetryPlanner>((request, caller) =>
        {
            CycleRef item = Editable(request.CycleId, caller);
            RequireActive(item);
            cycles.Ask(item.Suite, item.Product, item.Cycle, null);
        });
        rpc.Do<StopPlanner>((request, caller) =>
        {
            CycleRef item = Editable(request.CycleId, caller);
            ChatData chat = cycles.Planner(item.Suite, item.Cycle);
            chats.Stop(item.Suite, chat, "Stopped.");
            chat.Problem = "Stopped.";
            cycles.Run(item.Suite, item.Cycle).IsAnswerDue = false;
        });
    }

    private CycleRef Editable(string cycleId, Caller caller, string? productId = null)
    {
        CycleRef item = guard.Cycle(cycleId, caller);
        if (productId is not null && item.Product.Id != productId)
        {
            throw DevException.Missing("The mission");
        }

        guard.Require(item.Suite, caller, PermissionKeys.RunAi, item.Product);
        return item;
    }

    private void RequireActive(CycleRef item)
        => guard.Active(item.Suite, item.Product, item.Suite.Lines.Find(item.Cycle.LineId));

    private CycleList List(ListCycles request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        return new()
        {
            Cycles = [.. suite.Products
                .Where(product => (request.ProductId is null || product.Id == request.ProductId) && product.Cycles.Count > 0 && access.Has(suite.Data, caller.Id, PermissionKeys.SeeChanges, product))
                .SelectMany(product => product.Cycles.Where(cycle => request.LineId is null || cycle.LineId == request.LineId).OrderByDescending(cycle => cycle.Number).Select(cycle => new CycleRef(suite, product, cycle)))
                .ToList()
                .Select(item => views.Summary(item, caller))],
        };
    }

    private IdResult Save(SaveCycle request, Caller caller)
    {
        CycleInfo info = request.Cycle;
        (SuiteState suite, ProductData product) = guard.Product(info.ProductId, caller);
        string userId = caller.Require().Id;
        guard.Require(suite, caller, PermissionKeys.RunAi, product);
        if (suite.Lines.Find(info.LineId) is not { } line || line.ProductId != product.Id)
        {
            throw DevException.Missing("The line");
        }

        guard.Active(suite, product, line);
        Check(info);
        CycleData? cycle = product.Cycles.FirstOrDefault(item => item.Id == info.Id);
        if (cycle is null && info.Id.Length > 0)
        {
            throw DevException.Missing("The mission");
        }

        // Once on it is a setting of the mission, so only turning it on takes whoever may merge.
        if (info.AutoMerge && cycle?.AutoMerge != true)
        {
            guard.Require(suite, caller, PermissionKeys.Merge, product);
        }

        List<List<string>> named = Agents(suite, info, cycle);
        bool isNew = cycle is null;
        if (cycle is null)
        {
            cycle = new() { Id = Ids.New(), Number = ++product.NextCycle };
            product.Cycles.Add(cycle);
        }

        bool isMoved = !isNew && cycle.LineId != line.Id;
        cycle.LineId = line.Id;
        cycle.Name = info.Name.Trim();
        cycle.AtOnce = info.AtOnce;
        cycle.IntervalMinutes = info.IntervalMinutes;
        cycle.MaxUnmerged = info.MaxUnmerged;
        cycle.MaxRuns = info.MaxRuns;
        cycle.AutoComplete = info.AutoComplete;
        cycle.AutoMerge = info.AutoMerge;
        cycle.StatusMinutes = info.StatusMinutes;
        cycle.ConfirmsPrompts = info.ConfirmsPrompts;
        cycle.AgentIds = named;
        if (cycles.AgentsOf(suite, product, cycle).Count == 0)
        {
            throw new DevException("Choose a shared agent for the mission.");
        }

        cycles.Run(suite, cycle);
        ChatData planner = cycles.Planner(suite, cycle);
        if (isMoved)
        {
            // What it was looking at is another line's.
            cycles.Halt(suite, cycle);
            planner.LineId = line.Id;
        }

        if (isNew && request.Message.Trim() is { Length: > 0 } message)
        {
            cycles.Ask(suite, product, cycle, Said(suite, product, userId, message, []));
        }

        return new() { Id = cycle.Id };
    }

    private void Check(CycleInfo info)
    {
        guard.Interval(info.StatusMinutes);
        if (string.IsNullOrWhiteSpace(info.Name) || info.Name.Trim().Length > longestName)
        {
            throw new DevException($"A mission needs a name of up to {longestName} characters.");
        }

        if (info.IntervalMinutes < 1 || info.IntervalMinutes > longestInterval)
        {
            throw new DevException("A mission picks at most every minute and at least once a year.");
        }

        if (info.AtOnce < 1 || info.AtOnce > mostAtOnce)
        {
            throw new DevException($"A mission keeps 1 to {mostAtOnce} changes working.");
        }

        if (info.MaxUnmerged < 1 || info.MaxUnmerged > mostChanges || info.MaxRuns < 1 || info.MaxRuns > mostChanges)
        {
            throw new DevException("A limit is at least 1.");
        }
    }

    // An agent it already had may have been taken back since, and goes without a word.
    private List<List<string>> Agents(SuiteState suite, CycleInfo info, CycleData? cycle)
    {
        HashSet<string> had = [.. (cycle?.AgentIds ?? []).SelectMany(group => group)];
        foreach (string agentId in info.AgentIds.SelectMany(group => group).Where(agentId => !agents.IsOpen(suite, agentId) && !had.Contains(agentId)))
        {
            throw agents.Find(suite, agentId) is null ? DevException.Missing("An agent") : DevException.Forbidden("A mission uses only shared agents.");
        }

        return [.. info.AgentIds.Select(group => group.Distinct().Where(agentId => agents.IsOpen(suite, agentId)).ToList()).Where(group => group.Count > 0)];
    }

    private ChatEntryData Said(SuiteState suite, ProductData product, string userId, string text, List<QuoteData> quotes)
    {
        if (text.Length > mostAsked || (text.Length == 0 && quotes.Count == 0))
        {
            throw new DevException($"Say something of up to {mostAsked} characters.");
        }

        return new() { Id = Ids.New(), AuthorId = userId, AuthorRole = access.Actual(() => access.RoleOf(suite.Data, userId, product)), Text = text, Quotes = quotes, Time = time.GetUtcNow() };
    }

    private void Ask(AskPlanner request, Caller caller)
    {
        CycleRef item = Editable(request.CycleId, caller);
        RequireActive(item);
        CycleRunData run = cycles.Run(item.Suite, item.Cycle);
        List<QuoteData> quotes = [.. request.QuoteIds.Distinct().Select(id => run.Comments.FirstOrDefault(comment => comment.Id == id) ?? throw DevException.Missing("The comment"))
            .Select(comment => new QuoteData { Id = comment.Id, AuthorId = comment.AuthorId, AuthorRole = comment.AuthorRole, Text = comment.Text, AttachmentIds = [.. comment.AttachmentIds] })];
        cycles.Ask(item.Suite, item.Product, item.Cycle, Said(item.Suite, item.Product, caller.Require().Id, request.Text.Trim(), quotes));
    }

    private void Pause(PauseCycle request, Caller caller)
    {
        CycleRef item = Editable(request.CycleId, caller, request.ProductId);
        if (!request.IsPaused)
        {
            RequireActive(item);
            cycles.Resume(item.Suite, item.Product, item.Cycle);
            return;
        }

        item.Cycle.IsPaused = true;
        item.Cycle.PauseReason = $"{voices.Mark(caller.Require().Id)} paused it";
        cycles.Halt(item.Suite, item.Cycle);
    }
}
