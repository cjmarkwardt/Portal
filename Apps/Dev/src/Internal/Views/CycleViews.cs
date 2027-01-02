namespace Markwardt.Portal.Dev;

/// <summary>What a viewer is shown of cycles; only within <see cref="IStore.Run{T}" />.</summary>
internal interface ICycleViews
{
    /// <summary>A cycle as its bar shows it.</summary>
    /// <param name="item">The cycle.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    CycleSummary Summary(CycleRef item, Caller caller);

    /// <summary>A cycle's page.</summary>
    /// <param name="item">The cycle.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    CycleView Page(CycleRef item, Caller caller);

    /// <summary>What a developer may choose from for a cycle of a product.</summary>
    /// <param name="item">The product.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    CycleOptions Options(ProductRef item, Caller caller);
}

/// <inheritdoc />
/// <param name="cycles">The cycles.</param>
/// <param name="access">The permissions.</param>
/// <param name="agents">The agents.</param>
/// <param name="agentViews">What is shown of agents.</param>
/// <param name="chats">Says whether the planner is answering.</param>
/// <param name="chatViews">What is shown of chats.</param>
/// <param name="views">What is shown of changes and lines.</param>
/// <param name="addresses">The readable addresses.</param>
/// <param name="voices">Names people in what Dev and the AI wrote.</param>
internal sealed class CycleViews(ICycles cycles, IAccess access, IAgents agents, IAgentViews agentViews, ISideChats chats, IChatViews chatViews, IViews views, IAddresses addresses, IVoices voices) : ICycleViews
{
    /// <inheritdoc />
    public CycleSummary Summary(CycleRef item, Caller caller)
    {
        (SuiteState suite, ProductData product, CycleData cycle) = item;
        CycleStanding standing = cycles.Standing(suite, product, cycle);
        CycleRunData run = cycles.Run(suite, cycle);
        LineSummary? line = suite.Lines.Find(cycle.LineId) is { } found ? views.Line(suite, found) : null;

        // What an engine said of a failure is for those who see the AI work.
        string? why = standing.Why is not null && standing.Why == run.Problem && !access.Has(suite.Data, caller.Id, PermissionKeys.SeeWork, product)
            ? "Its planner failed and tries again"
            : standing.Why;
        return new()
        {
            Id = cycle.Id,
            Address = addresses.Cycle(suite, product, cycle),
            SuiteId = suite.Id,
            ProductId = product.Id,
            ProductName = product.Name,
            ProductAddress = addresses.Product(suite, product),
            LineId = cycle.LineId,
            LineName = line?.Name ?? "",
            LineAddress = line?.Address ?? addresses.Product(suite, product),
            Name = cycle.Name,
            State = standing.State,
            Why = why is null ? null : voices.Named(why),
            Counts = standing.Counts,
            Runs = cycle.Runs,
            MaxRuns = cycle.MaxRuns,
            IsPicking = suite.Jobs.Find(run.PickJobId) is not null,
            NextPick = standing.NextPick,
            CanEdit = access.Has(suite.Data, caller.Id, PermissionKeys.RunAi, product),
        };
    }

    /// <inheritdoc />
    public CycleView Page(CycleRef item, Caller caller)
    {
        (SuiteState suite, ProductData product, CycleData cycle) = item;
        CycleRunData run = cycles.Run(suite, cycle);
        CycleSummary summary = Summary(item, caller);
        return new()
        {
            Summary = summary,
            Info = summary.CanEdit ? Settings(product, cycle) : new() { Id = cycle.Id, ProductId = product.Id, LineId = cycle.LineId, Name = cycle.Name },
            Can = access.Can(suite.Data, caller.Id, product),
            IsInUse = suite.Data.State == LifeState.Active && product.State == LifeState.Active && suite.Lines.Find(cycle.LineId)?.State == LifeState.Active,
            Changes = [.. run.Picks.AsEnumerable().Reverse().Select(pick => Change(suite, product, pick, caller))],
            Comments = views.Comments(suite, product, run.Comments, caller),
            DiscussionLocked = run.DiscussionLocked,
            Planner = summary.CanEdit ? Planner(item, run, caller) : null,
        };
    }

    /// <inheritdoc />
    public CycleOptions Options(ProductRef item, Caller caller)
    {
        (SuiteState suite, ProductData product) = item;
        AgentUse use = new() { Product = product };
        return new()
        {
            Lines = [.. views.Lines(suite, product.Id).Where(line => line.State == LifeState.Active)],
            Agents = [.. agentViews.Open(suite).Select(agent => agentViews.Choice(suite, agent, use))],
            DefaultAgentIds = [.. agents.For(suite, DefaultUse.Missions, product)
                .Select(group => (IReadOnlyList<string>)[.. group.Where(agentId => agents.IsOpen(suite, agentId))])
                .Where(group => group.Count > 0)],
            CanMerge = access.Has(suite.Data, caller.Id, PermissionKeys.Merge, product),
            CanDictate = access.Has(suite.Data, caller.Id, PermissionKeys.Dictate, product),
        };
    }

    private CycleInfo Settings(ProductData product, CycleData cycle)
        => new()
        {
            Id = cycle.Id,
            ProductId = product.Id,
            LineId = cycle.LineId,
            Name = cycle.Name,
            AtOnce = cycle.AtOnce,
            IntervalMinutes = cycle.IntervalMinutes,
            MaxUnmerged = cycle.MaxUnmerged,
            MaxRuns = cycle.MaxRuns,
            AutoComplete = cycle.AutoComplete,
            AutoMerge = cycle.AutoMerge,
            StatusMinutes = cycle.StatusMinutes,
            ConfirmsPrompts = cycle.ConfirmsPrompts,
            AgentIds = [.. cycle.AgentIds.Select(group => group.ToList())],
        };

    private PlannerView Planner(CycleRef item, CycleRunData run, Caller caller)
    {
        ChatData chat = cycles.Planner(item.Suite, item.Cycle);
        bool isAnswering = chats.IsAnswering(item.Suite, chat);
        bool isOpen = !isAnswering && chat.Entries is [.., { IsAnswer: false }];
        return new()
        {
            Messages = chatViews.Messages(item.Suite, item.Product, chat, caller),
            IsAnswering = isAnswering,
            Activity = item.Suite.Jobs.Find(chat.JobId)?.Activity,
            IsWaiting = isOpen && run.IsAnswerDue,
            Problem = isOpen && !run.IsAnswerDue ? chat.Problem ?? "That was not answered." : null,
        };
    }

    private CycleChange Change(SuiteState suite, ProductData product, CyclePickData pick, Caller caller)
    {
        if (suite.Changes.Find(pick.ChangeId) is not { } change)
        {
            return new() { Number = pick.Number, Title = pick.Title, Picked = pick.Time, Status = CycleChangeStatus.Gone, Detail = pick.Reason is null ? "Deleted" : $"Deleted: {pick.Reason}" };
        }

        bool seesWork = access.Has(suite.Data, caller.Id, PermissionKeys.SeeWork, product);
        string? detail = change.State == ChangeState.Cancelled ? change.CancelReason
            : !seesWork ? null
            : change.State switch
            {
                ChangeState.Working or ChangeState.Merging => suite.Jobs.Find(change.JobId)?.Activity,
                ChangeState.Paused => change.Pause is { } pause ? voices.Named(pause.Reason) : null,
                ChangeState.Failed => change.FailureReason is { } failure ? voices.Named(failure) : null,
                _ => null,
            };
        return new()
        {
            Number = change.Number,
            Title = change.Title,
            Picked = pick.Time,
            Status = cycles.Status(suite, change),
            Change = views.Change(suite, change, caller),
            Detail = string.IsNullOrWhiteSpace(detail) ? null : detail,
        };
    }
}
