namespace Markwardt.Portal.Dev;

/// <summary>Requests about prompts and the AI's work.</summary>
/// <param name="store">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="machine">The change states.</param>
/// <param name="briefs">The engines of changes.</param>
/// <param name="attachments">The attached files.</param>
/// <param name="worker">The worker.</param>
/// <param name="people">The users.</param>
/// <param name="time">The clock.</param>
internal sealed class WorkHandlers(IStore store, IGuard guard, IAccess access, IChangeMachine machine, IBriefs briefs, IAttachments attachments, IWorkerClient worker, IPeople people, TimeProvider time) : IHandlers
{
    private readonly TimeSpan lockTime = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<SavePrompt, IdResult>(Save);
        rpc.Do<RemovePrompt>(Remove);
        rpc.Do<LockPrompt>(Lock);
        rpc.Do<UnlockPrompt>((request, caller) =>
        {
            ChangeData change = guard.Change(request.ChangeId, caller).Change;
            PromptData prompt = Find(change, request.PromptId);
            if (prompt.LockedById == caller.Id)
            {
                prompt.LockedById = null;
            }
        });
        rpc.Do<AllowPromptEditor>(Allow);
        rpc.Do<SendPrompt>(Send);
        rpc.Do<PauseWork>((request, caller) =>
        {
            ChangeRef item = Runnable(request.ChangeId, caller);
            machine.Pause(item.Suite, item.Change, request.Mode, caller.Require().Id);
        });
        rpc.Do<ResumeWork>((request, caller) =>
        {
            ChangeRef item = Runnable(request.ChangeId, caller);
            guard.Active(item.Suite, item.Product);
            RequireEngine(item, caller);
            machine.Resume(item.Suite, item.Change, caller.Require().Id);
        });
        rpc.Do<DropWork>((request, caller) =>
        {
            ChangeRef item = Runnable(request.ChangeId, caller);
            guard.Active(item.Suite, item.Product);
            machine.Drop(item.Suite, item.Change);
            machine.Touch(item.Change, caller.Id);
        });
        rpc.Do<SetAutoResume>(AutoResume);
        rpc.Do<SwitchSettings>((request, caller) =>
        {
            ChangeRef item = Runnable(request.ChangeId, caller);
            guard.Active(item.Suite, item.Product);
            EngineData engine = RequireEngine(item, caller);
            Allowed(engine, request.Model, request.Effort);
            machine.Switch(item.Suite, item.Change, request.Model, request.Effort);
            machine.Touch(item.Change, caller.Id);
        });
        rpc.Do<MoveEngine>((request, caller) =>
        {
            ChangeRef item = Runnable(request.ChangeId, caller);
            guard.Active(item.Suite, item.Product);
            EngineData target = item.Suite.Data.Engines.FirstOrDefault(engine => engine.Id == request.EngineId) ?? throw DevException.Missing("The engine");
            if (!access.MayUse(item.Suite.Data, caller.Id, target, item.Product))
            {
                throw DevException.Forbidden("You may not use that engine.");
            }

            machine.Move(item.Suite, item.Change, target, caller.Require().Id);
        });
        rpc.Add<UpdateCheckpoint, Done>(Checkpoint);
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

    private EngineData RequireEngine(ChangeRef item, Caller caller)
    {
        EngineData engine = briefs.EngineOf(item.Suite, item.Change) ?? throw new DevException("Its engine is gone. Move it to another.");
        return access.MayUse(item.Suite.Data, caller.Id, engine, item.Product) ? engine : throw DevException.Forbidden($"You may not use {engine.Name}.");
    }

    private void Allowed(EngineData engine, string? model, string? effort)
    {
        if (engine.Models.Count == 0)
        {
            return;
        }

        if (model is not null && engine.Models.All(option => option.Name != model))
        {
            throw new DevException($"{engine.Name} does not allow the model {model}.");
        }

        if (effort is not null && !engine.Models.Where(option => model is null || option.Name == model).Any(option => option.Efforts.Count == 0 || option.Efforts.Contains(effort)))
        {
            throw new DevException($"{engine.Name} does not allow the effort {effort}.");
        }
    }

    private PromptData Find(ChangeData change, string promptId)
        => change.Prepared.Concat(change.Queued).FirstOrDefault(prompt => prompt.Id == promptId) ?? throw DevException.Missing("The prompt");

    private bool IsLockedByOther(PromptData prompt, string userId)
        => prompt.LockedById is not null && prompt.LockedById != userId && prompt.LockedUntil > time.GetUtcNow();

    // A queued prompt is changed by those who may run AI work; a prepared one by developers, its reporter or whom they let.
    private void RequireEditor(ChangeRef item, Caller caller, PromptData prompt)
    {
        string userId = caller.Require().Id;
        if (item.Change.Queued.Contains(prompt))
        {
            guard.Require(item.Suite, caller, PermissionKeys.RunAi, item.Product);
            return;
        }

        bool isOwn = access.Has(item.Suite.Data, userId, PermissionKeys.Report, item.Product)
            && ((prompt.IsFirst && item.Change.ReporterId == userId) || prompt.EditorIds.Contains(userId) || item.Change.EditorIds.Contains(userId));
        if (!isOwn)
        {
            guard.Require(item.Suite, caller, PermissionKeys.EditPrompts, item.Product);
        }
    }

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
        guard.Active(item.Suite, item.Product);
        if (string.IsNullOrWhiteSpace(request.Text))
        {
            throw new DevException("The prompt is empty.");
        }

        PromptData prompt;
        if (request.PromptId is null)
        {
            guard.Require(item.Suite, caller, PermissionKeys.EditPrompts, item.Product);
            prompt = new() { Id = Ids.New(), IsFirst = item.Change.Prepared.Count == 0 && !item.Change.WorkedOn };
            item.Change.Prepared.Add(prompt);
        }
        else
        {
            prompt = Find(item.Change, request.PromptId);
            RequireEditor(item, caller, prompt);
            if (IsLockedByOther(prompt, user.Id))
            {
                throw new DevException("Someone else is editing it.");
            }
        }

        attachments.Check(item.Suite, user.Id, [.. request.AttachmentIds.Except(prompt.AttachmentIds)]);
        prompt.Text = request.Text;
        prompt.AuthorId = user.Id;
        prompt.AttachmentIds = [.. request.AttachmentIds];
        if (item.Change.Queued.Contains(prompt))
        {
            // It now runs on the authority of who wrote it last.
            prompt.UserId = user.Id;
        }

        item.Change.CreditIds.Add(user.Id);
        item.Change.TrackerIds.Add(user.Id);
        DisarmMerge(item, user.Id);
        machine.Touch(item.Change, user.Id);
        return new() { Id = prompt.Id };
    }

    private void Remove(RemovePrompt request, Caller caller)
    {
        ChangeRef item = guard.Change(request.ChangeId, caller);
        PromptData prompt = Find(item.Change, request.PromptId);
        RequireEditor(item, caller, prompt);
        if (IsLockedByOther(prompt, caller.Require().Id))
        {
            throw new DevException("Someone else is editing it.");
        }

        item.Change.Prepared.Remove(prompt);
        item.Change.Queued.Remove(prompt);
        machine.Touch(item.Change, caller.Id);
    }

    private void Lock(LockPrompt request, Caller caller)
    {
        ChangeRef item = guard.Change(request.ChangeId, caller);
        PromptData prompt = Find(item.Change, request.PromptId);
        RequireEditor(item, caller, prompt);
        string userId = caller.Require().Id;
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

    private void Allow(AllowPromptEditor request, Caller caller)
    {
        ChangeRef item = guard.Change(request.ChangeId, caller);
        guard.Require(item.Suite, caller, PermissionKeys.EditPrompts, item.Product);
        if (request.UserId != item.Change.ReporterId && item.Change.Comments.All(comment => comment.AuthorId != request.UserId))
        {
            throw new DevException("Only the reporter or someone who commented can be let in.");
        }

        HashSet<string> editors = request.PromptId is null ? item.Change.EditorIds : Find(item.Change, request.PromptId).EditorIds;
        if (request.Allowed)
        {
            editors.Add(request.UserId);
        }
        else
        {
            editors.Remove(request.UserId);
            if (request.PromptId is null)
            {
                item.Change.Prepared.ForEach(prompt => prompt.EditorIds.Remove(request.UserId));
            }
        }
    }

    private void Send(SendPrompt request, Caller caller)
    {
        ChangeRef item = Runnable(request.ChangeId, caller);
        (SuiteState suite, ProductData product, ChangeData change) = item;
        PortalUser user = caller.Require();
        guard.Active(suite, product);
        if (change.State is ChangeState.Merging or ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled)
        {
            throw new DevException("It takes no prompts in this state.");
        }

        if (change.LineId is null)
        {
            throw new DevException("Choose a line first.");
        }

        EngineData engine;
        if (change.EngineId is null)
        {
            engine = (request.EngineId is null
                    ? briefs.DefaultEngine(suite, product)
                    : suite.Data.Engines.FirstOrDefault(other => other.Id == request.EngineId))
                ?? throw new DevException("Choose an engine.");
        }
        else
        {
            engine = briefs.EngineOf(suite, change) ?? throw new DevException("Its engine is gone. Move it to another.");
            if (request.EngineId is not null && request.EngineId != engine.Id)
            {
                throw new DevException("The change is locked to its engine. Move it first.");
            }
        }

        if (!access.MayUse(suite.Data, user.Id, engine, product))
        {
            throw DevException.Forbidden($"You may not use {engine.Name}.");
        }

        Allowed(engine, request.Model, request.Effort);
        PromptData? prepared = null;
        if (request.PromptId is not null)
        {
            prepared = change.Prepared.FirstOrDefault(prompt => prompt.Id == request.PromptId) ?? throw DevException.Missing("The prompt");
            if (IsLockedByOther(prepared, user.Id))
            {
                throw new DevException("Someone else is editing it.");
            }
        }

        string text = request.Text ?? prepared?.Text ?? "";
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new DevException("The prompt is empty.");
        }

        string[] files = [.. (prepared?.AttachmentIds ?? []).Union(request.AttachmentIds)];
        attachments.Check(suite, user.Id, [.. request.AttachmentIds.Except(prepared?.AttachmentIds ?? [])]);
        PromptData next = new() { Id = Ids.New(), Text = text, AuthorId = user.Id, UserId = user.Id, AttachmentIds = [.. files], Model = request.Model, Effort = request.Effort };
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

        change.EngineId ??= engine.Id;
        DisarmMerge(item, user.Id);
        machine.Prompt(suite, change, next, request.Queue);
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
            RequireEngine(item, caller);
        }

        pause.ResumeAt = at;
        pause.BelowUsage = request.BelowUsage;
        pause.IsLimit = false;
        pause.UserId = caller.Require().Id;
        machine.Touch(item.Change, caller.Id);
    }

    private async Task<Done> Checkpoint(UpdateCheckpoint request, Caller caller, CancellationToken cancellation = default)
    {
        Checkpoint checkpoint = await store.Run(
            () =>
            {
                ChangeRef item = Updatable(request.ChangeId, caller);
                return new Checkpoint { Suite = item.Suite.Ref, ProductId = item.Product.Id, ChangeId = item.Change.Id, Title = item.Change.Title, Credits = people.Contributors(item.Change.CreditIds) };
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
        guard.Active(item.Suite, item.Product);
        return item.Change.State is ChangeState.Paused or ChangeState.Ready or ChangeState.Failed && item.Change.JobId is null
            ? item
            : throw new DevException("The checkpoint can be updated while nothing runs.");
    }

    private void Loop(StartLoop request, Caller caller)
    {
        ChangeRef item = Runnable(request.ChangeId, caller);
        (SuiteState suite, ProductData product, ChangeData change) = item;
        PortalUser user = caller.Require();
        guard.Active(suite, product);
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

        if (change.EngineId is null)
        {
            change.EngineId = request.EngineId ?? briefs.DefaultEngine(suite, product)?.Id;
        }

        RequireEngine(item, caller);
        if (change.State is ChangeState.Complete or ChangeState.Failed)
        {
            change.State = ChangeState.Ready;
            change.FailureReason = null;
        }

        change.Loop = new() { Text = request.Text, IntervalMinutes = request.IntervalMinutes, MaxRuns = request.MaxRuns, Until = request.Until, UserId = user.Id };
        change.TrackerIds.Add(user.Id);
        change.CreditIds.Add(user.Id);
        DisarmMerge(item, user.Id);
        machine.Touch(change, user.Id);
        machine.Loop(suite, change);
    }
}
