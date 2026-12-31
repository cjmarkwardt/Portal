namespace Markwardt.Portal.Dev;

/// <summary>Requests about changes and their discussions.</summary>
/// <param name="rpcStore">The state.</param>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="factory">Makes changes.</param>
/// <param name="machine">The change states.</param>
/// <param name="jobs">The jobs.</param>
/// <param name="briefs">What the AI is given.</param>
/// <param name="views">The views.</param>
/// <param name="attachments">The attached files.</param>
/// <param name="worker">The worker.</param>
/// <param name="notifier">The notifications.</param>
/// <param name="time">The clock.</param>
/// <param name="rolling">The lines nobody chooses.</param>
/// <param name="dependencies">What changes wait on.</param>
/// <param name="pins">Records where a change starts.</param>
/// <param name="agents">The agents.</param>
/// <param name="agentViews">What is shown of agents.</param>
/// <param name="voices">Names people.</param>
/// <param name="limits">The daily limits of those with no role.</param>
internal sealed class ChangeHandlers(IStore rpcStore, IGuard guard, IAccess access, IChangeFactory factory, IChangeMachine machine, IJobs jobs, IBriefs briefs, IViews views, IAttachments attachments, IWorkerClient worker, INotifier notifier, TimeProvider time, IRollingLines rolling, IDependencies dependencies, IPins pins, IAgents agents, IAgentViews agentViews, IVoices voices, IPostLimits limits) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<AddChange, IdResult>(Add);
        rpc.Run<SendReport, IdResult>(Report);
        rpc.Do<OpenChange>(Open);
        rpc.Do<DiscardAttachment>((request, caller) => attachments.Discard(request.AttachmentId, caller));
        rpc.Do<EditReport>(EditReport);
        rpc.Do<SetKeepWhole>((request, caller) =>
        {
            ChangeRef item = guard.Change(request.ChangeId, caller);
            guard.Require(item.Suite, caller, PermissionKeys.SeeWork, item.Product);
            item.Change.IsKept = request.Keep;
        });
        rpc.Run<GetReportOptions, ReportOptions>(Options);
        rpc.Run<GetChange, ChangeView>((request, caller) => views.ChangePage(guard.Readable(request.ChangeId, caller), caller));
        rpc.Run<ListChanges, ChangeList>(List);
        rpc.Do<AddComment>(Comment);
        rpc.Do<EditComment>(Edit);
        rpc.Do<DeleteComment>(Delete);
        rpc.Do<LockDiscussion>((request, caller) =>
        {
            ChangeRef item = guard.Change(request.ChangeId, caller);
            guard.Require(item.Suite, caller, PermissionKeys.Moderate, item.Product);
            item.Change.DiscussionLocked = request.Locked;
        });
        rpc.Do<SetTitle>(Title);
        rpc.Do<SetLabels>(Labels);
        rpc.Do<SetLine>(Line);
        rpc.Do<SetDependency>(Depend);
        rpc.Do<RemoveDependency>(Undepend);
        rpc.Do<MarkSeen>((request, caller) =>
        {
            ChangeRef item = guard.Change(request.ChangeId, caller);
            if (caller.Id is { } id)
            {
                item.Change.Seen[id] = time.GetUtcNow();
            }
        });
        rpc.Do<SetFollowing>((request, caller) =>
        {
            ChangeData change = guard.Change(request.ChangeId, caller).Change;
            string id = caller.Require().Id;
            if (request.Followed)
            {
                change.FollowedByIds.Add(id);
            }
            else
            {
                change.FollowedByIds.Remove(id);
            }
        });
        rpc.Add<Replicate, IdResult>(Replicate);
        rpc.Do<CancelChange>(Cancel);
        rpc.Do<ReopenChange>(Reopen);
        rpc.Do<DeleteChange>(Remove);
        rpc.Do<SetComplete>(Complete);
        rpc.Do<SetAuto>(Auto);
        rpc.Do<SetAutoUpdate>(AutoUpdate);
        rpc.Do<MergeChange>((request, caller) =>
        {
            ChangeRef item = guard.Change(request.ChangeId, caller);
            guard.Require(item.Suite, caller, PermissionKeys.Merge, item.Product);
            if (request.Despite)
            {
                guard.Require(item.Suite, caller, PermissionKeys.MergeRejected, item.Product);
            }

            guard.Active(item);
            machine.Merge(item.Suite, item.Change, caller.Require().Id, request.Despite);
        });
    }

    private IdResult Add(AddChange request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        PortalUser user = caller.Require();
        guard.Require(suite, caller, PermissionKeys.AddChanges, product);
        guard.Active(suite, product);
        string discussion = request.Discussion.Trim();
        string prompt = request.Prompt.Trim();
        if (discussion.Length == 0 && prompt.Length == 0)
        {
            throw new DevException("Say what it is about, in the discussion or the prompt.");
        }

        if (prompt.Length == 0 && request.PromptAttachmentIds.Count > 0)
        {
            throw new DevException("Write the prompt its files go with.");
        }

        if (request.LineId is not null)
        {
            guard.Active(suite, product, suite.Lines.Find(request.LineId) is { } found && found.ProductId == product.Id ? found : throw DevException.Missing("The line"));
        }

        attachments.Check(suite, user.Id, [.. request.DiscussionAttachmentIds, .. request.PromptAttachmentIds]);

        // Everything asked is checked before the change is made, so that a refusal leaves nothing behind.
        AgentPick? pick = Settled(request, suite, product, caller);
        List<DependencyData> waits = Waits(request, suite, product, caller);

        // Whoever reads either of the two, the AI included, is told the version.
        prompt = Seen(prompt, request.SeenInVersion);
        ChangeData change = factory.Create(suite, product, request.LineId, user.Id, Seen(discussion, request.SeenInVersion), request.DiscussionAttachmentIds, prompt, request.PromptAttachmentIds);
        change.LabelIds = Applicable(suite, product, request.LabelIds);
        change.OwnLabels = change.LabelIds.Count > 0 ? true : null;
        change.Agent = pick;
        change.AutoComplete = request.AutoComplete;
        change.AutoCompleteBy = request.AutoComplete ? user.Id : null;
        change.AutoMerge = request.AutoMerge;
        change.AutoMergeBy = request.AutoMerge ? user.Id : null;
        change.AutoUpdateMinutes = request.AutoUpdateMinutes;
        change.Mode = request.Mode ?? (request.Start ? ChangeMode.Act : ChangeMode.Plan);
        change.Dependencies = waits;
        change.WasBlocked = dependencies.Unmet(suite, change).Count > 0;
        PromptData? first = change.Prepared.FirstOrDefault();
        if (request.Start)
        {
            // The first prepared prompt is sent rather than left.
            change.Prepared.Remove(first!);
            first!.UserId = user.Id;
            machine.Prompt(suite, change, first, false);
        }

        machine.Title(suite, change, first);
        return new() { Id = change.Id };
    }

    private IdResult Report(SendReport request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        PortalUser user = caller.Require();
        guard.Require(suite, caller, PermissionKeys.Report, product);
        guard.Active(suite, product);
        string title = request.Title.ReplaceLineEndings(" ").Trim();
        string discussion = request.Discussion.Trim();
        if (title.Length == 0 && discussion.Length == 0)
        {
            throw new DevException("Say what it is about, in the title or the discussion.");
        }

        if (title.Length > 200)
        {
            throw new DevException("A title has up to 200 characters.");
        }

        if (request.SeenInVersion is { Length: > 0 } && product.Kind != ProductKind.Maintained)
        {
            throw new DevException("Only a maintained product has versions to name.");
        }

        attachments.Check(suite, user.Id, request.DiscussionAttachmentIds);
        limits.Take(suite, product, caller, true);
        ChangeData change = factory.Create(suite, product, null, user.Id, Seen(discussion, request.SeenInVersion), request.DiscussionAttachmentIds, "", [], isReport: true);
        if (title.Length > 0)
        {
            change.Title = title;
            change.HasOwnTitle = true;
        }

        change.LabelIds = Applicable(suite, product, request.LabelIds);
        change.OwnLabels = change.LabelIds.Count > 0 ? true : null;
        change.Mode = ChangeMode.Plan;
        Announce(suite, product, user.Id);
        return new() { Id = change.Id };
    }

    private string Seen(string text, string? version)
        => text.Length > 0 && version?.ReplaceLineEndings(" ").Trim() is { Length: > 0 and <= 50 } seen ? $"{text}\n\nSeen in version {seen}." : text;

    // Those who triage hear how many reports wait.
    private void Announce(SuiteState suite, ProductData product, string userId)
    {
        int waiting = suite.Changes.Count(change => change.ProductId == product.Id && change.State == ChangeState.Report);
        notifier.Tell(
            suite,
            new() { Kind = NoticeKinds.Reports, Thing = $"reports:{product.Id}", Title = product.Name, Text = waiting == 1 ? "1 report to triage" : $"{waiting} reports to triage", Path = $"_/products/{product.Id}" },
            suite.Data.Members.Keys.Where(id => id != userId && access.Actual(() => access.Has(suite.Data, id, PermissionKeys.Triage, product))));
    }

    private void Triaged(SuiteState suite, string productId)
    {
        if (!suite.Changes.Any(change => change.ProductId == productId && change.State == ChangeState.Report))
        {
            notifier.Withdraw($"reports:{productId}");
        }
    }

    private void Open(OpenChange request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        guard.Require(suite, caller, PermissionKeys.AddChanges, product);
        guard.Active(suite, product, suite.Lines.Find(change.LineId));
        if (change.State != ChangeState.Report)
        {
            throw new DevException("It is not waiting to be opened.");
        }

        change.State = ChangeState.Open;
        change.IsUnopened = false;
        change.WasBlocked = dependencies.Unmet(suite, change).Count > 0;
        pins.Pin(suite, change);
        machine.Touch(change, caller.Id);
        machine.Title(suite, change);
        Triaged(suite, product.Id);
    }

    // What is a person's own stays theirs: the reporter may edit what they reported while they may report.
    private void EditReport(EditReport request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        PortalUser user = caller.Require();
        guard.Require(suite, caller, PermissionKeys.Report, product);
        guard.Active(suite, product);
        if (change.ReporterId != user.Id || change.ReportWriterId is not null)
        {
            throw DevException.Forbidden("Only whoever reported it edits the report.");
        }

        if (change.DiscussionLocked && !access.Has(suite.Data, user.Id, PermissionKeys.Moderate, product))
        {
            throw DevException.Forbidden("The discussion is locked.");
        }

        if (string.IsNullOrWhiteSpace(request.Text) && change.ReportAttachmentIds.Count == 0)
        {
            throw new DevException("The report is empty.");
        }

        change.Report = request.Text;
        change.ReporterRole = access.Actual(() => access.RoleOf(suite.Data, user.Id, product));
        machine.Touch(change, user.Id);
    }

    // What a new change is to depend on.
    private List<DependencyData> Waits(AddChange request, SuiteState suite, ProductData product, Caller caller)
    {
        if (request.Dependencies.Count == 0)
        {
            return [];
        }

        guard.Require(suite, caller, PermissionKeys.Triage, product);
        List<DependencyData> waits = [];
        foreach (DependencyChoice choice in request.Dependencies.DistinctBy(choice => choice.ChangeId))
        {
            dependencies.Check(suite, product.Id, request.LineId ?? rolling.Only(suite, product), Visible(suite, choice.ChangeId, caller));
            waits.Add(new() { ChangeId = choice.ChangeId, Strict = choice.Strict });
        }

        return waits;
    }

    // A change of the suite that the caller may see.
    private ChangeData Visible(SuiteState suite, string changeId, Caller caller)
    {
        ChangeRef item = guard.Change(changeId, caller);
        return item.Suite.Id == suite.Id ? item.Change : throw DevException.Missing("The change");
    }

    private void Depend(SetDependency request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        guard.Require(suite, caller, PermissionKeys.Triage, product);
        guard.Active(suite, product, suite.Lines.Find(change.LineId));
        ChangeData on = Visible(suite, request.OnChangeId, caller);
        dependencies.Check(suite, change, on);
        DependencyData? held = change.Dependencies.FirstOrDefault(dependency => dependency.ChangeId == on.Id);
        if (held is null)
        {
            change.Dependencies.Add(new() { ChangeId = on.Id, Strict = request.Strict });
        }
        else
        {
            held.Strict = request.Strict;
        }

        if (dependencies.Unmet(suite, change).Count > 0)
        {
            change.WasBlocked = true;
            if (change.State is ChangeState.Complete or ChangeState.Failed)
            {
                change.State = ChangeState.Ready;
                change.FailureReason = null;
                machine.Note(change, "No longer complete, as it now waits on another change.");
            }
        }

        machine.Touch(change, caller.Id);
        machine.Unblock(suite);
    }

    private void Undepend(RemoveDependency request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        guard.Require(suite, caller, PermissionKeys.Triage, product);
        guard.Active(suite, product, suite.Lines.Find(change.LineId));
        if (change.State is ChangeState.Merged or ChangeState.Released)
        {
            throw new DevException("Nothing more happens to it.");
        }

        if (change.Dependencies.RemoveAll(dependency => dependency.ChangeId == request.OnChangeId) == 0)
        {
            throw new DevException("It does not depend on that change.");
        }

        machine.Touch(change, caller.Id);
        machine.Unblock(suite);
    }

    // The agent a new change is put on, if one was chosen for it.
    private AgentPick? Settled(AddChange request, SuiteState suite, ProductData product, Caller caller)
    {
        if (request.LabelIds.Count > 0)
        {
            guard.Require(suite, caller, PermissionKeys.Triage, product);
        }

        if (request.AutoMerge)
        {
            guard.Require(suite, caller, PermissionKeys.Merge, product);
        }

        if (request.Mode is { } mode && !Enum.IsDefined(mode))
        {
            throw new DevException("Choose a mode.");
        }

        if (request.AutoUpdateMinutes is { } delay)
        {
            RequireDelay(delay);
        }

        if (request.Start || request.AgentId is not null || request.AutoComplete || request.AutoUpdateMinutes is not null || request.Mode is not null)
        {
            guard.Require(suite, caller, PermissionKeys.RunAi, product);
        }

        if (request.Start && string.IsNullOrWhiteSpace(request.Prompt))
        {
            throw new DevException("Write a prompt to start work.");
        }

        if (request.Start && request.LineId is null && rolling.Only(suite, product) is null)
        {
            throw new DevException("Choose a line to start work.");
        }

        if (request.AgentId is null)
        {
            return !request.Start || agents.Default(suite, product) is not null
                ? null
                : throw new DevException(agentViews.Open(suite).Count == 0 ? "Add an agent to the suite to start AI work." : "Choose an agent.");
        }

        AgentPick pick = new() { AgentId = request.AgentId, LevelId = request.LevelId ?? agents.Find(suite, request.AgentId)?.DefaultLevelId ?? "" };
        return agents.Level(suite, pick) is not null && agents.MayPut(suite, caller.Require().Id, pick.AgentId)
            ? pick
            : throw DevException.Forbidden("That agent is not one you may choose.");
    }

    private ReportOptions Options(GetReportOptions request, Caller caller)
    {
        (SuiteState suite, ProductData product) = guard.Product(request.ProductId, caller);
        caller.Require();
        guard.Require(suite, caller, PermissionKeys.Report, product);
        bool canRun = access.Has(suite.Data, caller.Id, PermissionKeys.RunAi, product);
        return new()
        {
            CanAdd = access.Has(suite.Data, caller.Id, PermissionKeys.AddChanges, product),
            CanRun = canRun,
            CanDictate = access.Has(suite.Data, caller.Id, PermissionKeys.Dictate, product),
            CanMerge = access.Has(suite.Data, caller.Id, PermissionKeys.Merge, product),
            CanDepend = access.Has(suite.Data, caller.Id, PermissionKeys.Triage, product),
            Agents = canRun ? agentViews.Choices(suite, new() { UserId = caller.Id, Product = product }) : [],
            Default = canRun ? agents.Default(suite, product) : null,
            Labels = views.Labels(suite, [product.Id]),
        };
    }

    private HashSet<string> Applicable(SuiteState suite, ProductData product, IReadOnlyList<string> labelIds)
        => [.. labelIds.Where(id => suite.Data.Labels.Any(label => label.Id == id && (label.ProductId is null || label.ProductId == product.Id)))];

    private ChangeList List(ListChanges request, Caller caller)
    {
        SuiteState suite = guard.Suite(request.SuiteId, caller);
        IEnumerable<ChangeData> changes = suite.Changes
            .Where(change => access.Has(suite.Data, caller.Id, PermissionKeys.SeeChanges, suite.Products.Find(change.ProductId))
                && (request.ProductId is null || change.ProductId == request.ProductId)
                && (request.LineId is null || change.LineId == request.LineId)
                && (request.State is null || change.State == request.State)
                && (request.LabelId is null || change.LabelIds.Contains(request.LabelId))
                && (string.IsNullOrWhiteSpace(request.Text) || change.Title.Contains(request.Text, StringComparison.OrdinalIgnoreCase)
                    || change.Report.Contains(request.Text, StringComparison.OrdinalIgnoreCase)
                    || (access.Has(suite.Data, caller.Id, PermissionKeys.SeeWork, suite.Products.Find(change.ProductId)) && Prompts(change, caller.Id).Any(prompt => prompt.Contains(request.Text, StringComparison.OrdinalIgnoreCase)))
                    || $"#{change.Number}" == request.Text.Trim()));
        return new() { Changes = [.. changes.OrderByDescending(change => change.Updated).Select(change => views.Change(suite, change, caller))] };
    }

    // A change can be reported with a prompt alone, so what was asked of the AI is searched as well.
    private IEnumerable<string> Prompts(ChangeData change, string? userId)
        => change.Prepared.Concat(change.Queued).Where(prompt => prompt.IsSeenBy(userId)).Select(prompt => prompt.Text)
            .Concat(change.Thread.Where(entry => entry.Kind == ThreadEntryKind.Prompt).Select(entry => entry.Text));

    private void Comment(AddComment request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        PortalUser user = caller.Require();
        guard.Require(suite, caller, PermissionKeys.Report, product);
        guard.Active(suite, product);
        if (change.DiscussionLocked && !access.Has(suite.Data, user.Id, PermissionKeys.Moderate, product))
        {
            throw DevException.Forbidden("The discussion is locked.");
        }

        if (string.IsNullOrWhiteSpace(request.Text) && request.AttachmentIds.Count == 0)
        {
            throw new DevException("The comment is empty.");
        }

        if (request.File is not null)
        {
            guard.Require(suite, caller, PermissionKeys.SeeFiles, product);
        }

        attachments.Check(suite, user.Id, request.AttachmentIds);
        limits.Take(suite, product, caller, false);
        change.Comments.Add(new()
        {
            Id = Ids.New(),
            AuthorId = user.Id,
            AuthorRole = access.Actual(() => access.RoleOf(suite.Data, user.Id, product)),
            Text = request.Text,
            Time = time.GetUtcNow(),
            AttachmentIds = [.. request.AttachmentIds],
            File = request.File,
            Line = request.Line,
        });
        change.CreditIds.Add(user.Id);
        machine.Touch(change, user.Id);
        machine.Activity(suite, change, $"{voices.Mark(user.Id)} commented", user.Id);
    }

    private void Edit(EditComment request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        CommentData comment = change.Comments.FirstOrDefault(item => item.Id == request.CommentId) ?? throw DevException.Missing("The comment");
        guard.Require(suite, caller, PermissionKeys.Report, product);
        guard.Active(suite, product);
        if (comment.AuthorId != caller.Id)
        {
            throw DevException.Forbidden("Only its author edits a comment.");
        }

        if (change.DiscussionLocked && !access.Has(suite.Data, caller.Id, PermissionKeys.Moderate, product))
        {
            throw DevException.Forbidden("The discussion is locked.");
        }

        if (string.IsNullOrWhiteSpace(request.Text) && comment.AttachmentIds.Count == 0)
        {
            throw new DevException("The comment is empty.");
        }

        comment.Text = request.Text;
        comment.AuthorRole = access.Actual(() => access.RoleOf(suite.Data, comment.AuthorId, product));
        machine.Touch(change, caller.Id);
    }

    private void Delete(DeleteComment request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        CommentData comment = change.Comments.FirstOrDefault(item => item.Id == request.CommentId) ?? throw DevException.Missing("The comment");
        if (comment.AuthorId != caller.Id || !access.Has(suite.Data, caller.Id, PermissionKeys.Report, product))
        {
            guard.Require(suite, caller, PermissionKeys.Moderate, product);
        }

        change.Comments.Remove(comment);
        Unquote(change, comment.Id);
    }

    // A deleted comment goes from the prompts not yet sent, and a prompt that was nothing else goes with it.
    private void Unquote(ChangeData change, string commentId)
    {
        bool Emptied(PromptData prompt)
            => prompt.Quotes.RemoveAll(quote => quote.Id == commentId) > 0 && prompt.Quotes.Count == 0 && string.IsNullOrWhiteSpace(prompt.Text) && prompt.AttachmentIds.Count == 0;

        change.Prepared.RemoveAll(Emptied);
        change.Queued.RemoveAll(Emptied);
        if (change.Retry is { } retry && Emptied(retry))
        {
            change.Retry = null;
        }
    }

    // What is a person's own stays theirs: the reporter of a change may retitle it while they may report.
    private void Title(SetTitle request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        guard.Require(suite, caller, change.ReporterId == caller.Id ? PermissionKeys.Report : PermissionKeys.Triage, product);
        guard.Active(suite, product);
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 200)
        {
            throw new DevException("A title has up to 200 characters.");
        }

        change.Title = request.Title.Trim();
        change.HasOwnTitle = true;
        machine.Touch(change, caller.Id);
    }

    private void Labels(SetLabels request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        guard.Require(suite, caller, PermissionKeys.Triage, product);
        guard.Active(suite, product);
        change.LabelIds = Applicable(suite, product, request.LabelIds);
        change.OwnLabels = true;
        machine.Touch(change, caller.Id);
    }

    private void Line(SetLine request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        if (change.ReporterId != caller.Id || !access.Has(suite.Data, caller.Id, PermissionKeys.Report, product))
        {
            guard.Require(suite, caller, PermissionKeys.Triage, product);
        }

        guard.Active(suite, product);
        if (change.State is not (ChangeState.Open or ChangeState.Report) || change.WorkedOn)
        {
            throw new DevException("The line of a change that was worked on cannot be changed. Replicate it instead.");
        }

        if (request.LineId is not null && request.LineId != change.LineId)
        {
            guard.Active(suite, product, suite.Lines.Find(request.LineId) is { } found && found.ProductId == product.Id ? found : throw DevException.Missing("The line"));
        }

        string? lineId = request.LineId ?? rolling.Only(suite, product);
        dependencies.CheckLine(suite, change, lineId);
        if (lineId != change.LineId)
        {
            change.LineId = lineId;
            if (!change.IsUnopened)
            {
                pins.Pin(suite, change);
            }
        }

        machine.Touch(change, caller.Id);
    }

    private async Task<IdResult> Replicate(Replicate request, Caller caller, CancellationToken cancellation = default)
    {
        (GetPatch? patch, string suiteId) = await rpcStore.Run(
            () =>
            {
                (SuiteState suite, ProductData product, ChangeData source) = Replicable(request, caller);
                return (source.HasCopy ? new GetPatch { Suite = suite.Ref, ProductId = product.Id, ChangeId = source.Id, LineId = source.LineId } : null, suite.Id);
            },
            cancellation);
        string changes = patch is null ? "" : (await worker.Send(patch, cancellation)).Text;
        return await rpcStore.Run(
            () =>
            {
                (SuiteState suite, ProductData product, ChangeData source) = Replicable(request, caller);
                PortalUser user = caller.Require();
                // Only what whoever replicates it sees goes over.
                PromptData? first = source.Prepared.FirstOrDefault(prompt => prompt.IsFirst && prompt.IsSeenBy(user.Id));
                if (first is null && source.Thread.FirstOrDefault(entry => entry.Kind == ThreadEntryKind.Prompt) is { } sent)
                {
                    first = new() { Id = sent.Id, OwnerId = user.Id, Text = sent.Text, AuthorId = sent.WriterId ?? sent.AuthorId, AuthorRole = sent.AuthorRole, AttachmentIds = [.. sent.AttachmentIds], Quotes = [.. sent.Quotes] };
                }

                ChangeData copy = factory.Create(suite, product, request.LineId, user.Id, source.Report, source.ReportAttachmentIds, "", []);

                // What was reported stays its writer's words.
                copy.ReportWriterId = source.ReportWriterId ?? source.ReporterId;
                copy.ReporterRole = source.ReporterRole;
                if (first is not null)
                {
                    copy.Prepared.Add(first with { Id = Ids.New(), IsFirst = true, LockedById = null, UserId = null, IsReturned = false, IsOfPausedWork = false, AttachmentIds = [.. first.AttachmentIds], Quotes = [.. first.Quotes] });
                }

                copy.Title = source.Title;
                copy.HasOwnTitle = true;
                copy.LabelIds = [.. source.LabelIds];
                copy.OwnLabels = source.OwnLabels;
                copy.OriginalId = source.OriginalId ?? source.Id;
                copy.Mode = source.Mode;
                string diff = changes.Length <= 200_000 ? changes : changes[..200_000] + "\n[The rest of the changes is left out.]";
                copy.History = $"This change replicates one made on another line. Make the same change here.\n\n{briefs.Digest(source)}\nThe original's file changes:\n{diff}";
                source.OriginalId ??= source.Id;
                machine.Title(suite, copy, copy.Prepared.FirstOrDefault());
                machine.Touch(copy, user.Id);
                return new IdResult { Id = copy.Id };
            },
            cancellation);
    }

    private ChangeRef Replicable(Replicate request, Caller caller)
    {
        ChangeRef item = guard.Change(request.ChangeId, caller);
        guard.Require(item.Suite, caller, PermissionKeys.Replicate, item.Product);
        guard.Require(item.Suite, caller, PermissionKeys.SeeFiles, item.Product);
        if (item.Change.State == ChangeState.Report)
        {
            throw new DevException("Open it first.");
        }

        if (item.Suite.Lines.Find(request.LineId) is not { } target || target.ProductId != item.Product.Id || request.LineId == item.Change.LineId)
        {
            throw new DevException("Replicate onto another line of the same product.");
        }

        guard.Active(item.Suite, item.Product, target);

        return item;
    }

    private void Cancel(CancelChange request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        if (!(change.State == ChangeState.Report && change.ReporterId == caller.Id && access.Has(suite.Data, caller.Id, PermissionKeys.Report, product)))
        {
            guard.Require(suite, caller, PermissionKeys.Cancel, product);
        }

        if (change.State is not (ChangeState.Report or ChangeState.Open or ChangeState.Paused or ChangeState.Ready or ChangeState.Complete or ChangeState.Failed))
        {
            throw new DevException(change.State == ChangeState.Working ? "Pause it first." : "It can no longer be cancelled.");
        }

        if (request.DuplicateOfId is { } original && !(suite.Changes.Find(original) is { } other && other.Id != change.Id && other.ProductId == change.ProductId && other.DuplicateOf != change.Id))
        {
            throw new DevException("A change duplicates another change of the same product.");
        }

        machine.Stop(suite, change);
        change.State = ChangeState.Cancelled;
        change.Cancelled = time.GetUtcNow();
        change.DuplicateOf = request.DuplicateOfId;
        change.CancelReason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        change.CancelledBy = caller.Id;
        change.Queued.Clear();
        change.Pause = null;
        change.Retry = null;
        change.Interrupted = false;
        change.Loop = null;
        change.AutoComplete = false;
        change.AutoMerge = false;
        jobs.Drop(suite, change, true);
        machine.Touch(change, caller.Id);
        notifier.Withdraw($"change:{change.Id}");
        machine.Activity(suite, change, "Cancelled", caller.Id);
        Triaged(suite, product.Id);
        foreach (ChangeData waiting in dependencies.Dependents(suite, change.Id).Where(other => other.State is not (ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled)))
        {
            // Whoever has work waiting on it, which now waits for good.
            if ((waiting.Loop?.UserId ?? waiting.Queued.FirstOrDefault()?.UserId ?? waiting.AutoMergeBy ?? waiting.AutoCompleteBy) is { } starter && starter != caller.Id)
            {
                machine.Needs(suite, waiting, starter, $"{dependencies.Name(suite, change, waiting)}, which it depends on, was cancelled");
            }
        }
    }

    private void Reopen(ReopenChange request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        guard.Require(suite, caller, PermissionKeys.Cancel, product);
        guard.Active(suite, product, suite.Lines.Find(change.LineId));
        if (change.State != ChangeState.Cancelled)
        {
            throw new DevException("It is not cancelled.");
        }

        change.State = change.WorkedOn ? ChangeState.Ready : change.IsUnopened ? ChangeState.Report : ChangeState.Open;
        change.Cancelled = null;
        change.CancelReason = null;
        change.DuplicateOf = null;
        machine.Touch(change, caller.Id);
    }

    private void Remove(DeleteChange request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        guard.Require(suite, caller, PermissionKeys.DeleteChanges, product);
        if (change.State is ChangeState.Merged or ChangeState.Released)
        {
            throw new DevException("A merged change stays, as what it did stays in the code.");
        }

        if (change.State is ChangeState.Working or ChangeState.Merging)
        {
            throw new DevException("Stop its work first.");
        }

        IReadOnlyList<ChangeData> waiting = dependencies.Dependents(suite, change.Id);
        if (waiting.FirstOrDefault(other => other.State != ChangeState.Cancelled) is { } other)
        {
            throw new DevException($"{dependencies.Name(suite, other, change)} depends on it. Remove that dependency first.");
        }

        foreach (ChangeData cancelled in waiting)
        {
            cancelled.Dependencies.RemoveAll(dependency => dependency.ChangeId == change.Id);
        }

        machine.Stop(suite, change);
        jobs.Forget(suite, change);
        suite.Changes.Remove(change.Id);
        notifier.Withdraw($"change:{change.Id}");
        Triaged(suite, product.Id);
    }

    private void Complete(SetComplete request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        guard.Require(suite, caller, PermissionKeys.RunAi, product);
        guard.Active(suite, product, suite.Lines.Find(change.LineId));
        if (request.Complete)
        {
            machine.Complete(suite, change);
        }
        else if (change.State is ChangeState.Complete or ChangeState.Failed)
        {
            change.State = ChangeState.Ready;
            change.FailureReason = null;

            // Marked incomplete by hand, so it must not complete itself straight away.
            change.AutoComplete = false;
        }
        else
        {
            throw new DevException("It is not complete.");
        }

        machine.Touch(change, caller.Id);
    }

    private void RequireDelay(int minutes)
    {
        if (minutes is < 0 or > 525600)
        {
            throw new DevException("A delay is between none and a year.");
        }
    }

    private void AutoUpdate(SetAutoUpdate request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        PortalUser user = caller.Require();
        guard.Active(suite, product, suite.Lines.Find(change.LineId));
        guard.Require(suite, caller, PermissionKeys.RunAi, product);
        if (change.State is ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled)
        {
            throw new DevException("Nothing more happens to it.");
        }

        if (change.State == ChangeState.Report)
        {
            throw new DevException("Open it first.");
        }

        if (request.Minutes is not { } minutes)
        {
            change.AutoUpdateMinutes = null;
            change.AutoUpdateFrom = null;
            machine.Touch(change, user.Id);
            return;
        }

        RequireDelay(minutes);

        // It spends what the change's agent spends, so it takes whoever may have that agent work.
        if (agents.Of(suite, change) is { } pick && agents.Level(suite, pick) is not null && !agents.MayPrompt(suite, change, pick, user.Id))
        {
            throw DevException.Forbidden("You may not have its agent work.");
        }

        // It checks as soon as it is turned on; a change of the delay counts from the last check.
        if (change.AutoUpdateMinutes is null)
        {
            change.AutoUpdateFrom = null;
        }

        change.AutoUpdateMinutes = minutes;
        machine.Touch(change, user.Id);
        machine.AutoUpdate(suite, change);
    }

    private void Auto(SetAuto request, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = guard.Change(request.ChangeId, caller);
        PortalUser user = caller.Require();
        guard.Active(suite, product, suite.Lines.Find(change.LineId));
        if (change.State is ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled)
        {
            throw new DevException("Nothing more happens to it.");
        }

        if (change.State == ChangeState.Report)
        {
            throw new DevException("Open it first.");
        }

        if (request.AutoComplete != change.AutoComplete)
        {
            guard.Require(suite, caller, PermissionKeys.RunAi, product);
            change.AutoComplete = request.AutoComplete;
            change.AutoCompleteBy = user.Id;
        }

        if (request.AutoMerge != change.AutoMerge)
        {
            guard.Require(suite, caller, request.AutoMerge ? PermissionKeys.Merge : PermissionKeys.RunAi, product);
            change.AutoMerge = request.AutoMerge;
            change.AutoMergeBy = user.Id;
        }

        machine.Touch(change, user.Id);
        machine.Automate(suite, change);
    }
}
