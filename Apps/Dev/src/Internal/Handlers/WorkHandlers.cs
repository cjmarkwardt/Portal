namespace Markwardt.Portal.Dev;

/// <summary>Requests about prompts and the AI's work.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="machine">The change states.</param>
/// <param name="attachments">The attached files.</param>
/// <param name="worker">The worker.</param>
/// <param name="people">The users.</param>
/// <param name="time">The clock.</param>
/// <param name="agents">The agents.</param>
/// <param name="agentViews">What is shown of agents.</param>
/// <param name="chats">The side chats.</param>
internal sealed class WorkHandlers(IStore store, IGuard guard, IAccess access, IChangeMachine machine, IAttachments attachments, IWorkerClient worker, IPeople people, TimeProvider time, IAgents agents, IAgentViews agentViews, ISideChats chats) : IHandlers
{
    private readonly TimeSpan lockTime = TimeSpan.FromMinutes(1);
    private readonly string implement = "Fully implement the plan.";

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<SavePrompt, IdResult>(Save);
        rpc.Do<RemovePrompt>(Remove);
        rpc.Do<SharePrompt>(Share);
        rpc.Do<LockPrompt>(Lock);
        rpc.Do<UnlockPrompt>((request, caller) =>
        {
            ChangeData change = guard.Change(request.ChangeId, caller).Change;
            PromptData prompt = Find(change, request.PromptId, caller.Require().Id);
            if (prompt.LockedById == caller.Id)
            {
                prompt.LockedById = null;
            }
        });
        rpc.Do<SendPrompt>(Send);
        rpc.Do<PauseWork>((request, caller) =>
        {
            ChangeRef item = Runnable(request.ChangeId, caller);
            machine.Pause(item.Suite, item.Change, request.Mode, caller.Require().Id);
        });
        rpc.Do<ResumeWork>((request, caller) =>
        {
            ChangeRef item = Runnable(request.ChangeId, caller);
            guard.Active(item);
            RequireAgent(item, caller);
            machine.Resume(item.Suite, item.Change, caller.Require().Id);
        });
        rpc.Do<DropWork>((request, caller) =>
        {
            ChangeRef item = Runnable(request.ChangeId, caller);
            guard.Active(item);
            machine.Drop(item.Suite, item.Change);
            machine.Touch(item.Change, caller.Id);
        });
        rpc.Do<SetAutoResume>(AutoResume);
        rpc.Do<SetMode>(Mode);
        rpc.Add<UpdateCheckpoint, Done>(Checkpoint);
        rpc.Do<UpdateChange>((request, caller) =>
        {
            ChangeRef item = Runnable(request.ChangeId, caller);
            guard.Active(item);
            machine.Update(item.Suite, item.Change, caller.Require().Id);
        });
        rpc.Do<StartLoop>(Loop);
        rpc.Do<CancelLoop>((request, caller) =>
        {
            ChangeRef item = Runnable(request.ChangeId, caller);
            item.Change.Loop = null;
            machine.Touch(item.Change, caller.Id);
            machine.Automate(item.Suite, item.Change);
        });
    }

    private ChangeRef Runnable(string changeId, Caller caller)
    {
        ChangeRef item = guard.Change(changeId, caller);
        guard.Require(item.Suite, caller, PermissionKeys.RunAi, item.Product);
        return item;
    }

    // The change's agent, or the default, must be there and open to whoever asks.
    private void RequireAgent(ChangeRef item, Caller caller)
    {
        string agentId = agents.Of(item.Suite, item.Change)
            ?? throw new DevException(agentViews.Open(item.Suite).Count == 0 ? "Add an agent to the suite to start AI work." : "Choose an agent.");
        if (agents.Find(item.Suite, agentId) is null)
        {
            throw new DevException("Its agent is gone. Choose another.");
        }

        if (!machine.MayRun(item.Suite, item.Change, caller.Require().Id))
        {
            throw DevException.Forbidden($"You may not use {agents.Name(item.Suite, agentId)}.");
        }
    }

    // Another's private prompt is as if it were not there.
    private PromptData Find(ChangeData change, string promptId, string userId)
        => change.Prepared.Concat(change.Queued).FirstOrDefault(prompt => prompt.Id == promptId && prompt.IsSeenBy(userId)) ?? throw DevException.Missing("The prompt");

    private bool IsLockedByOther(PromptData prompt, string userId)
        => prompt.LockedById is not null && prompt.LockedById != userId && prompt.LockedUntil > time.GetUtcNow();

    // A queued prompt is changed by those who may run AI work; a prepared one by developers.
    private void RequireEditor(ChangeRef item, Caller caller, PromptData prompt)
    {
        caller.Require();
        guard.Require(item.Suite, caller, item.Change.Queued.Contains(prompt) ? PermissionKeys.RunAi : PermissionKeys.EditPrompts, item.Product);
    }

    private void RequireOpened(ChangeData change)
    {
        if (change.State == ChangeState.Report)
        {
            throw new DevException("Open it first.");
        }
    }

    // What is asked to be quoted, keeping the words of what the prompt already quotes.
    private List<QuoteData> Quoted(ChangeData change, IReadOnlyList<string>? ids, List<QuoteData> held)
    {
        if (ids is null)
        {
            return held;
        }

        return [.. ids.Distinct().Select(id => held.FirstOrDefault(quote => quote.Id == id) ?? Quoted(change, id))];
    }

    private QuoteData Quoted(ChangeData change, string id)
    {
        if (id == Quote.ReportId && change.Report.Length > 0)
        {
            return new() { Id = id, AuthorId = change.ReportWriterId ?? change.ReporterId, AuthorRole = change.ReporterRole, Text = change.Report, AttachmentIds = [.. change.ReportAttachmentIds] };
        }

        CommentData comment = change.Comments.FirstOrDefault(item => item.Id == id) ?? throw DevException.Missing("The comment");
        return new() { Id = id, AuthorId = comment.AuthorId, AuthorRole = comment.AuthorRole, Text = comment.Text, AttachmentIds = [.. comment.AttachmentIds], File = comment.File, Line = comment.Line };
    }

    // The answers asked to be attached, keeping what the prompt already holds, whose chats may be gone.
    private List<AnswerData> Answered(ChangeRef item, string userId, IReadOnlyList<string>? ids, List<AnswerData> held)
        => ids is null ? held : [.. ids.Distinct().Select(id => held.FirstOrDefault(answer => answer.Id == id) ?? chats.Answer(item.Suite, userId, id, chat => chat.ChangeId == item.Change.Id))];

    // What someone without the permission to merge wrote must not merge by itself.
    private void DisarmMerge(ChangeRef item, string userId)
    {
        if (item.Change.AutoMerge && !access.Has(item.Suite.Data, userId, PermissionKeys.Merge, item.Product))
        {
            item.Change.AutoMerge = false;
        }
    }

    private IdResult Save(SavePrompt request, Caller caller)
    {
        ChangeRef item = guard.Change(request.ChangeId, caller);
        PortalUser user = caller.Require();
        guard.Active(item);
        RequireOpened(item.Change);
        PromptData prompt;
        if (request.PromptId is null)
        {
            guard.Require(item.Suite, caller, PermissionKeys.EditPrompts, item.Product);
            prompt = new() { Id = Ids.New(), OwnerId = user.Id, IsPrivate = true };
            item.Change.Prepared.Add(prompt);
        }
        else
        {
            prompt = Find(item.Change, request.PromptId, user.Id);
            RequireEditor(item, caller, prompt);
            if (IsLockedByOther(prompt, user.Id))
            {
                throw new DevException("Someone else is editing it.");
            }
        }

        attachments.Check(item.Suite, user.Id, [.. request.AttachmentIds.Except(prompt.AttachmentIds)]);
        List<QuoteData> quotes = Quoted(item.Change, request.QuoteIds, prompt.Quotes);
        if (string.IsNullOrWhiteSpace(request.Text) && quotes.Count == 0)
        {
            throw new DevException("The prompt is empty.");
        }

        prompt.Answers = Answered(item, user.Id, request.AnswerIds, prompt.Answers);
        prompt.Text = request.Text;
        prompt.Quotes = quotes;
        prompt.AuthorId = user.Id;
        prompt.AuthorRole = access.Actual(() => access.RoleOf(item.Suite.Data, user.Id, item.Product));
        prompt.AttachmentIds = [.. request.AttachmentIds];
        prompt.IsOfCycle = false;
        if (item.Change.Queued.Contains(prompt))
        {
            // It now runs on the authority of who wrote it last.
            prompt.UserId = user.Id;
        }

        // What only its owner sees is no part of the change yet: nobody is credited for it or told that it moved.
        if (!prompt.IsPrivate)
        {
            Contributed(item, user.Id);
        }

        return new() { Id = prompt.Id };
    }

    private void Contributed(ChangeRef item, string userId)
    {
        item.Change.CreditIds.Add(userId);
        DisarmMerge(item, userId);
        machine.Touch(item.Change, userId);
    }

    // Only whoever saved it shares it, which others may have built on since and so stays.
    private void Share(SharePrompt request, Caller caller)
    {
        ChangeRef item = guard.Change(request.ChangeId, caller);
        string userId = caller.Require().Id;
        guard.Active(item);
        PromptData prompt = Find(item.Change, request.PromptId, userId);
        if (!item.Change.Prepared.Contains(prompt))
        {
            throw new DevException("It is no longer a saved prompt.");
        }

        guard.Require(item.Suite, caller, PermissionKeys.EditPrompts, item.Product);
        if (prompt.Owner != userId)
        {
            throw DevException.Forbidden("Only whoever saved it shares it.");
        }

        if (!request.Shared && !prompt.IsPrivate)
        {
            throw new DevException("A shared prompt stays shared.");
        }

        if (!request.Shared || !prompt.IsPrivate)
        {
            return;
        }

        prompt.OwnerId = userId;
        prompt.IsPrivate = false;
        Contributed(item, userId);
    }

    private void Remove(RemovePrompt request, Caller caller)
    {
        ChangeRef item = guard.Change(request.ChangeId, caller);
        PromptData prompt = Find(item.Change, request.PromptId, caller.Require().Id);
        RequireEditor(item, caller, prompt);
        if (IsLockedByOther(prompt, caller.Require().Id))
        {
            throw new DevException("Someone else is editing it.");
        }

        item.Change.Prepared.Remove(prompt);
        item.Change.Queued.Remove(prompt);
        if (!prompt.IsPrivate)
        {
            machine.Touch(item.Change, caller.Id);
        }
    }

    private void Lock(LockPrompt request, Caller caller)
    {
        ChangeRef item = guard.Change(request.ChangeId, caller);
        string userId = caller.Require().Id;
        PromptData prompt = Find(item.Change, request.PromptId, userId);
        RequireEditor(item, caller, prompt);
        if (IsLockedByOther(prompt, userId))
        {
            if (!request.TakeOver)
            {
                throw new DevException("Someone else is editing it.");
            }

            guard.Require(item.Suite, caller, PermissionKeys.Moderate, item.Product);
        }

        prompt.LockedById = userId;
        prompt.LockedUntil = time.GetUtcNow() + lockTime;
    }

    private void Send(SendPrompt request, Caller caller)
    {
        ChangeRef item = Runnable(request.ChangeId, caller);
        (SuiteState suite, ProductData _, ChangeData change) = item;
        PortalUser user = caller.Require();
        guard.Active(item);
        RequireOpened(change);
        if (change.State is ChangeState.Merging or ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled)
        {
            throw new DevException("It takes no prompts in this state.");
        }

        if (change.LineId is null)
        {
            throw new DevException("Choose a line first.");
        }

        RequireAgent(item, caller);
        PromptData? prepared = null;
        if (request.PromptId is not null)
        {
            prepared = change.Prepared.FirstOrDefault(prompt => prompt.Id == request.PromptId && prompt.IsSeenBy(user.Id)) ?? throw DevException.Missing("The prompt");
            if (IsLockedByOther(prepared, user.Id))
            {
                throw new DevException("Someone else is editing it.");
            }
        }

        string text = request.Text ?? prepared?.Text ?? "";
        if (request.Act)
        {
            text = string.IsNullOrWhiteSpace(text) ? implement : $"{implement}\n\n{text}";
        }

        List<QuoteData> quotes = Quoted(change, request.QuoteIds, prepared?.Quotes ?? []);
        if (string.IsNullOrWhiteSpace(text) && quotes.Count == 0)
        {
            throw new DevException("The prompt is empty.");
        }

        string[] files = [.. (prepared?.AttachmentIds ?? []).Union(request.AttachmentIds)];
        attachments.Check(suite, user.Id, [.. request.AttachmentIds.Except(prepared?.AttachmentIds ?? [])]);
        // A prepared prompt sent as it is stays its writer's words.
        bool isUnchanged = prepared is not null && text == prepared.Text && request.QuoteIds is null && request.AnswerIds is null && request.AttachmentIds.Count == 0 && (prepared.AuthorId.Length > 0 || prepared.IsOfCycle);
        PromptData next = new()
        {
            Id = Ids.New(),
            Text = text,
            AuthorId = isUnchanged ? prepared!.AuthorId : user.Id,
            AuthorRole = isUnchanged ? prepared!.AuthorRole : access.Actual(() => access.RoleOf(suite.Data, user.Id, item.Product)),
            IsOfCycle = isUnchanged && prepared!.IsOfCycle,
            UserId = user.Id,
            AttachmentIds = [.. files],
            Quotes = quotes,
            Answers = Answered(item, user.Id, request.AnswerIds, prepared?.Answers ?? []),
        };
        if (prepared is not null)
        {
            change.Prepared.Remove(prepared);
        }

        // Starting work on a complete change marks it incomplete.
        if (change.State is ChangeState.Complete or ChangeState.Failed)
        {
            change.State = ChangeState.Ready;
            change.FailureReason = null;
        }

        DisarmMerge(item, user.Id);

        // Ahead of the prompt, so that what it starts, and what it joins, is told to act.
        if (request.Act)
        {
            machine.SetMode(suite, change, ChangeMode.Act, user.Id);
        }

        machine.Prompt(suite, change, next, request.Queue);
    }

    // Whoever may prompt the change switches it.
    private void Mode(SetMode request, Caller caller)
    {
        ChangeRef item = Runnable(request.ChangeId, caller);
        (SuiteState suite, ProductData _, ChangeData change) = item;
        guard.Active(item);
        if (!Enum.IsDefined(request.Mode))
        {
            throw new DevException("Choose a mode.");
        }

        RequireOpened(change);
        if (change.State is ChangeState.Merging or ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled)
        {
            throw new DevException("It takes no prompts in this state.");
        }

        if (agents.Of(suite, change) is { } agentId && agents.Find(suite, agentId) is not null && !machine.MayRun(suite, change, caller.Require().Id))
        {
            throw DevException.Forbidden($"You may not use {agents.Name(suite, agentId)}.");
        }

        machine.SetMode(suite, change, request.Mode, caller.Require().Id);
    }

    private void AutoResume(SetAutoResume request, Caller caller)
    {
        ChangeRef item = Runnable(request.ChangeId, caller);
        if (item.Change.State != ChangeState.Paused || item.Change.Pause is not { } pause)
        {
            throw new DevException("It is not paused.");
        }

        DateTimeOffset? at = request.At ?? (request.AfterMinutes is { } minutes ? time.GetUtcNow().AddMinutes(Math.Max(0, minutes)) : null);
        if (at is not null || request.BelowUsage is not null)
        {
            RequireAgent(item, caller);
        }

        pause.ResumeAt = at;
        pause.BelowUsage = request.BelowUsage;
        pause.IsLimit = false;
        pause.IsMaintenance = false;
        pause.UserId = caller.Require().Id;
        machine.Touch(item.Change, caller.Id);
    }

    private async Task<Done> Checkpoint(UpdateCheckpoint request, Caller caller, CancellationToken cancellation = default)
    {
        Checkpoint checkpoint = await store.Run(
            () =>
            {
                ChangeRef item = Updatable(request.ChangeId, caller);
                return new Checkpoint { Suite = item.Suite.Ref, ProductId = item.Product.Id, LineId = item.Change.LineId, ChangeId = item.Change.Id, Title = item.Change.Title, Credits = people.Contributors(item.Change.CreditIds) };
            },
            cancellation);
        CheckpointResult result = await worker.Send(checkpoint, cancellation);
        await store.Run(
            () =>
            {
                (SuiteState suite, ProductData _, ChangeData change) = Updatable(request.ChangeId, caller);
                change.Commit = result.Commit ?? change.Commit;
                change.HasFiles = result.HasChanges;
                change.CheckpointTime = time.GetUtcNow();
                change.CheckpointBehind = false;
                machine.Touch(change, caller.Id);
                machine.Automate(suite, change);
            },
            cancellation);
        return new();
    }

    private ChangeRef Updatable(string changeId, Caller caller)
    {
        ChangeRef item = Runnable(changeId, caller);
        guard.Active(item);
        return item.Change.State is ChangeState.Paused or ChangeState.Ready or ChangeState.Failed && item.Change.JobId is null
            ? item
            : throw new DevException("The checkpoint can be updated while nothing runs.");
    }

    private void Loop(StartLoop request, Caller caller)
    {
        ChangeRef item = Runnable(request.ChangeId, caller);
        (SuiteState suite, ProductData _, ChangeData change) = item;
        PortalUser user = caller.Require();
        guard.Active(item);
        RequireOpened(change);
        if (change.State is ChangeState.Merging or ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled || change.LineId is null)
        {
            throw new DevException(change.LineId is null ? "Choose a line first." : "It takes no prompts in this state.");
        }

        if (string.IsNullOrWhiteSpace(request.Text) || request.IntervalMinutes < 0 || request.MaxRuns <= 0)
        {
            throw new DevException("A loop needs a prompt, and a count above zero.");
        }

        // A loop that never ends and never waits would run without end.
        if (request.IntervalMinutes == 0 && request.MaxRuns is null && request.Until is null)
        {
            throw new DevException("Give a loop without a wait a count or an end.");
        }

        RequireAgent(item, caller);
        if (change.State is ChangeState.Complete or ChangeState.Failed)
        {
            change.State = ChangeState.Ready;
            change.FailureReason = null;
        }

        change.Loop = new() { Text = request.Text, IntervalMinutes = request.IntervalMinutes, MaxRuns = request.MaxRuns, Until = request.Until, UserId = user.Id, Role = access.Actual(() => access.RoleOf(suite.Data, user.Id, item.Product)) };
        change.CreditIds.Add(user.Id);
        DisarmMerge(item, user.Id);
        machine.Touch(change, user.Id);
        machine.Loop(suite, change);
    }
}
