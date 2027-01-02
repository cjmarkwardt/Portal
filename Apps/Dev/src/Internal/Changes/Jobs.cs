namespace Markwardt.Portal.Dev;

/// <summary>Hands AI work to the runner of its engine; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IJobs
{
    /// <summary>A job for what was chosen to do it, still to be said what it does.</summary>
    /// <param name="kind">What it is.</param>
    /// <param name="choice">What does it.</param>
    /// <returns>The job.</returns>
    JobData Create(JobKind kind, Assignment choice);

    /// <summary>Starts a job.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job, with its prompt and settings.</param>
    void Submit(SuiteState suite, JobData job);

    /// <summary>Joins a prompt to a job under way.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    /// <param name="prompt">The prompt.</param>
    void Send(SuiteState suite, JobData job, PromptData prompt);

    /// <summary>Says something to a job its runner has, which nothing waits to hear was taken.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    /// <param name="text">What to say.</param>
    void Say(SuiteState suite, JobData job, string text);

    /// <summary>Asks a job to pause.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    /// <param name="hard">Whether to cut it off.</param>
    /// <returns>False when no runner had taken the job, which is then gone without a word.</returns>
    bool Pause(SuiteState suite, JobData job, bool hard);

    /// <summary>Stops a job and forgets it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    void Cancel(SuiteState suite, JobData job);

    /// <summary>Has the worker delete a change's copy, and the runners what they keep of it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    void Forget(SuiteState suite, ChangeData change);

    /// <summary>Has the runners that worked on a change remove what they keep of it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <param name="isKept">Whether the AI's conversations are kept, since the change may be taken up again.</param>
    void Drop(SuiteState suite, ChangeData change, bool isKept);

    /// <summary>Has the runners that fixed a release remove what they kept for it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    void Drop(SuiteState suite, ReleaseData release);

    /// <summary>Has the runners that worked on a change drop their conversations of it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    void ForgetConversations(SuiteState suite, ChangeData change);

    /// <summary>Has the runners that answered in a side chat drop their conversations of it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="chat">The chat.</param>
    void Forget(SuiteState suite, ChatData chat);

    /// <summary>Gives up what was prepared for an update or merge.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    void Abandon(SuiteState suite, ChangeData change);

    /// <summary>The job as a runner gets it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    /// <returns>The job.</returns>
    RunnerJob ForRunner(SuiteState suite, JobData job);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="outbox">The requests to the worker.</param>
/// <param name="briefs">What the AI is given.</param>
/// <param name="lines">The line rules.</param>
/// <param name="engines">The engines.</param>
/// <param name="link">Wakes runners.</param>
/// <param name="time">The clock.</param>
/// <param name="voices">Says who wrote what.</param>
/// <param name="journals">The journals the AI has.</param>
/// <param name="describer">Says what the AI may give a change.</param>
/// <param name="agents">Says who helps.</param>
internal sealed class Jobs(IStore store, IOutbox outbox, IBriefs briefs, ILineRules lines, IEngines engines, IRunnerLink link, TimeProvider time, IVoices voices, IJournals journals, IChangeDescriber describer, IAgents agents) : IJobs
{
    /// <inheritdoc />
    public JobData Create(JobKind kind, Assignment choice)
        => new()
        {
            Id = Ids.New(),
            Kind = kind,
            Created = time.GetUtcNow(),
            EngineId = choice.Leaf.Engine.Id,
            ComputerId = choice.Leaf.Engine.ComputerId,
            OwnerId = choice.Leaf.Engine.OwnerId,
            IsOwn = choice.IsOwn,
            Model = choice.Leaf.Model,
            Effort = choice.Leaf.Effort,
            AgentId = choice.AgentId,
            AgentName = choice.Name,
            Image = choice.Leaf.Image,
            AgentIds = [.. choice.Leaf.Through.Select(agent => agent.Id)],
        };

    /// <inheritdoc />
    public void Submit(SuiteState suite, JobData job)
    {
        suite.Jobs.Add(job);
        job.Activity = $"Waiting for {store.Global.Runners.Find(job.ComputerId)?.Name ?? "a runner"}";
        link.Queue(new() { Id = Ids.New(), ComputerId = job.ComputerId!, SuiteId = suite.Id, WorkId = job.Id });
    }

    /// <inheritdoc />
    public void Send(SuiteState suite, JobData job, PromptData prompt)
    {
        if (job.Delivered is null)
        {
            // What the job was asked for so far stays first, a job from before writers were kept included.
            if (job.Asked.Count == 0)
            {
                job.Asked.Add(new() { Id = Ids.New(), Text = job.Prompt ?? "" });
            }

            job.Asked.Add(prompt);
            job.Prompt = $"{job.Prompt}\n\n{prompt.Text}";
            job.AttachmentIds.AddRange(prompt.Files.Except(job.AttachmentIds));
        }
        else
        {
            job.Joined.Add(prompt);
            // Known by the prompt's identifier, by which its runner says whether the work took it.
            Control(suite, job, RunnerJobKind.Send, voices.Prompt(prompt), prompt.Id, [.. prompt.Files
                .Select(suite.Attachments.Find)
                .OfType<AttachmentData>()
                .Select(file => new RunnerAttachment { Id = file.Id, Name = file.Name })]);
        }
    }

    /// <inheritdoc />
    public void Say(SuiteState suite, JobData job, string text)
        => Control(suite, job, RunnerJobKind.Send, text);

    /// <inheritdoc />
    public bool Pause(SuiteState suite, JobData job, bool hard)
    {
        if (job.Delivered is null)
        {
            suite.Jobs.Remove(job.Id);
            return false;
        }

        Control(suite, job, hard ? RunnerJobKind.Stop : RunnerJobKind.Pause, null);
        return true;
    }

    /// <inheritdoc />
    public void Cancel(SuiteState suite, JobData job)
    {
        if (job.Delivered is not null)
        {
            Control(suite, job, RunnerJobKind.Cancel, null);
        }

        suite.Jobs.Remove(job.Id);
    }

    /// <inheritdoc />
    public void Abandon(SuiteState suite, ChangeData change)
        => outbox.Add(new AbortUpdate { Suite = suite.Ref, ChangeId = change.Id });

    /// <inheritdoc />
    public void Forget(SuiteState suite, ChangeData change)
    {
        if (change.WorkedOn || change.IsPinned)
        {
            outbox.Add(new DeleteCopy { Suite = suite.Ref, ChangeId = change.Id });
        }

        Drop(suite, change, false);
    }

    /// <inheritdoc />
    public void Drop(SuiteState suite, ChangeData change, bool isKept)
    {
        foreach (string runnerId in change.RunnerIds)
        {
            Tell(runnerId, id => new()
            {
                Id = id,
                Kind = RunnerJobKind.Drop,
                SuiteId = suite.Id,
                ProductId = change.ProductId,
                ProductFolder = "",
                CopyKey = $"change-{change.Id}",
                SessionKey = change.Id,
                IsKeptForLater = isKept,
                LineId = change.LineId,
                IsMerged = change.State is ChangeState.Merged or ChangeState.Released,
            });
        }
    }

    /// <inheritdoc />
    public void Drop(SuiteState suite, ReleaseData release)
    {
        foreach (string runnerId in release.RunnerIds)
        {
            Tell(runnerId, id => new()
            {
                Id = id,
                Kind = RunnerJobKind.Drop,
                SuiteId = suite.Id,
                ProductId = release.ProductId,
                ProductFolder = "",
                CopyKey = $"change-{FixKey(release.Id)}",
                SessionKey = FixKey(release.Id),
            });
        }
    }

    /// <inheritdoc />
    public void ForgetConversations(SuiteState suite, ChangeData change)
    {
        foreach (string runnerId in change.RunnerIds)
        {
            Tell(runnerId, id => new()
            {
                Id = id,
                Kind = RunnerJobKind.ForgetConversations,
                SuiteId = suite.Id,
                ProductId = change.ProductId,
                ProductFolder = "",
                CopyKey = $"change-{change.Id}",
                SessionKey = change.Id,
            });
        }
    }

    /// <inheritdoc />
    public void Forget(SuiteState suite, ChatData chat)
    {
        foreach (string runnerId in chat.RunnerIds)
        {
            Tell(runnerId, id => new() { Id = id, Kind = RunnerJobKind.ForgetConversations, SuiteId = suite.Id, ProductId = "", ProductFolder = "", CopyKey = "", SessionKey = ChatKey(chat.Id) });
        }
    }

    /// <inheritdoc />
    public RunnerJob ForRunner(SuiteState suite, JobData job)
    {
        EngineData engine = engines.Find(job.EngineId) ?? throw new DevException("Its text engine is gone.");
        IReadOnlyList<string> connectors = Connectors(suite, job, engine);
        job.HasConnectors = connectors.Count > 0;
        RunnerJob given = new()
        {
            Id = job.Id,
            Kind = RunnerJobKind.Ask,
            SuiteId = suite.Id,
            ProductId = "",
            ProductFolder = "",
            CopyKey = "",
            Prompt = job.Asked.Count == 0 ? job.Prompt : string.Join("\n\n", job.Asked.Select(voices.Prompt)),
            Instructions = job.Kind == JobKind.Work && suite.Changes.Find(job.ChangeId) is { } worked
                ? $"{job.Instructions}\n\n## Mode\n{briefs.Mode(worked.Mode)}"
                : job.Instructions,
            Provider = engine.Provider.ToString().ToLowerInvariant(),
            EngineId = engine.Id,
            Priority = job.Priority,
            SignInId = engine.SignInId,
            Address = engine.Address,
            Connectors = connectors,
            Server = engine.Server,
            IsOnePromptAtATime = engine.IsOnePromptAtATime,
            ContextTokens = engine.ContextTokens,
            Model = job.Model,
            Effort = job.Effort,
        };
        ChangeData? change = suite.Changes.Find(job.ChangeId);
        IReadOnlyList<string> labels = change is null || job.Kind.ReadsOnly ? [] : describer.Labels(suite, change);
        if (job.Kind == JobKind.Title)
        {
            return given with { Shape = AnswerShape.Of<ChangeDescription>(labels.Count == 0 ? null : new Dictionary<string, IReadOnlyList<string>> { ["labels"] = labels }) };
        }

        if (job.Kind == JobKind.Highlights)
        {
            return given with { Shape = AnswerShape.Of<ReleaseHighlights>() };
        }

        if (job.Kind == JobKind.Brief)
        {
            return given with { Shape = AnswerShape.Of<PlannerNotes>() };
        }

        ReleaseData? release = change is null ? suite.Releases.Find(job.ReleaseId) : null;
        LineData line = change is null ? suite.Lines.Find(release?.LineId ?? job.LineId)! : briefs.LineOf(suite, change);
        ProductData product = suite.Products.Find(line.ProductId)!;
        string key = change?.Id ?? (release is null ? "" : FixKey(release.Id));
        bool reads = job.Kind.ReadsOnly;
        JournalAccess journal = journals.For(job.Kind);
        IReadOnlyList<JobHelper> helpers = Helpers(suite, job, product, line);
        return given with
        {
            Kind = reads ? RunnerJobKind.Chat : RunnerJobKind.Work,
            ProductId = product.Id,
            ProductFolder = product.FolderName,
            CopyKey = reads ? key : $"change-{key}",
            Folders = [product.FolderName, .. lines.Closure(suite, line).Select(used => suite.Products.Find(used.ProductId)!.FolderName)],

            // A merge keeps a copy and conversation of its own, apart from the change's.
            // Picks start anew, as all they go by is in what they are asked.
            SessionKey = job.Kind == JobKind.Pick ? $"pick-{job.Id}" : job.Kind == JobKind.Chat ? ChatKey(job.ChatId!) : job.Kind == JobKind.Merge ? $"{key}-merge" : key,
            History = job.History,
            Missed = job.Missed,
            Record = job.Record,
            LineId = line.Id,
            Images = Offer(job),
            Helpers = helpers,
            HelpsItself = job.HelpsItself,
            Instructions = $"{given.Instructions}\n\n{journals.Instructions(suite, line, journal)}".TrimEnd(),
            Journals = journal,
            IsOnce = job.Kind == JobKind.Pick,
            Shape = job.Kind == JobKind.Pick ? AnswerShape.Of<PlannerPicks>() : null,
            StatusMinutes = reads ? 0 : change is null ? 10 : suite.StatusMinutes(change),

            // A merge, an update and a fix have no prompt of anyone's to confirm.
            ConfirmsPrompts = job.Kind == JobKind.Work && change is { ConfirmsPrompts: true },
            Asks = new() { MayReject = job.MayReject, Labels = labels, Lines = change is null || reads ? [] : briefs.Kinds(suite, line) },
        };
    }

    private IReadOnlyList<string> Connectors(SuiteState suite, JobData job, EngineData engine)
        => MayUseConnectors(suite, job, engine) ? [.. engine.Connectors.Select(connector => connector.Id)] : [];

    // Services linked to an account are its owner's own, and their tools run without asking. So they go only with what
    // the owner asked for, and with nothing that runs by itself: every prompt the work answers has to be one they sent,
    // those before work that only goes on included.
    private bool MayUseConnectors(SuiteState suite, JobData job, EngineData engine)
    {
        ChangeData? change = suite.Changes.Find(job.ChangeId);
        if (engine.Connectors.Count == 0 || engine.OwnerId is not { Length: > 0 } owner || !job.IsOwn || job.UserId != owner || job.CycleId is not null || change?.CycleId is not null)
        {
            return false;
        }

        if (job.Kind == JobKind.Chat)
        {
            return suite.Chats.Find(job.ChatId) is { CycleId: null } chat && Owned(chat.Entries.Skip(chat.Entries.FindLastIndex(entry => entry.IsAnswer) + 1).Select(entry => entry.AuthorId), owner);
        }

        return job.Kind == JobKind.Work && change is not null && Owned(change.Thread.Skip(change.Thread.FindLastIndex(entry => entry.Kind == ThreadEntryKind.Summary) + 1).Where(entry => entry.Kind == ThreadEntryKind.Prompt).Select(entry => entry.AuthorId), owner);
    }

    private bool Owned(IEnumerable<string> senders, string owner)
        => senders.ToList() is { Count: > 0 } sent && sent.All(sender => sender == owner);

    // Nothing is offered of a local server whose models are missing, as what it can do is not known.
    private ImageOffer? Offer(JobData job)
        => job is { Kind.ReadsOnly: false, Image: { } use } && engines.FindImages(use.ImageEngineId) is { LacksModels: false } engine
            ? new() { Service = engine.Service with { Server = null }, MayEdit = use.Edits }
            : null;

    // What the job is handed out with is kept with it, since only that is taken in of what its runner then reports.
    private IReadOnlyList<JobHelper> Helpers(SuiteState suite, JobData job, ProductData product, LineData line)
    {
        (IReadOnlyList<HelperChoice> chosen, job.HelpsItself) = agents.Helpers(suite, job, product, line);
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        List<JobHelper> helpers = [];
        foreach (HelperChoice helper in chosen)
        {
            EngineData engine = helper.Leaf.Engine;
            helpers.Add(new()
            {
                Name = Named(helper.Agent.Name, names),
                Purpose = helper.Purpose,
                Provider = engine.Provider.ToString().ToLowerInvariant(),
                EngineId = engine.Id,
                SignInId = engine.SignInId,
                Address = engine.Address,
                Connectors = Connectors(suite, job, engine),
                Server = engine.Server,
                IsOnePromptAtATime = engine.IsOnePromptAtATime,
                ContextTokens = engine.ContextTokens,
                Model = helper.Leaf.Model,
                Effort = helper.Leaf.Effort,
            });
        }

        job.HasConnectors |= helpers.Any(helper => helper.Connectors.Count > 0);
        job.Helpers = [.. helpers.Zip(chosen, (given, helper) => new HelperData { Name = given.Name, AgentName = helper.Agent.Name, AgentIds = [.. helper.Leaf.Through.Select(agent => agent.Id)], EngineId = given.EngineId, Model = given.Model })];
        return helpers;
    }

    // An AI names a helper by plain letters, digits and hyphens, and no two alike.
    private string Named(string name, HashSet<string> names)
    {
        string plain = Regex.Replace(name, "[^A-Za-z0-9_]+", "-").Trim('-');
        plain = plain.Length == 0 ? "helper" : plain[..Math.Min(plain.Length, 50)];
        string called = plain;
        for (int number = 2; !names.Add(called); number++)
        {
            called = $"{plain}-{number}";
        }

        return called;
    }

    private string ChatKey(string chatId)
        => $"chat-{chatId}";

    private string FixKey(string releaseId)
        => $"fix-{releaseId}";

    private void Tell(string runnerId, Func<string, RunnerJob> job)
    {
        if (store.Global.Runners.Find(runnerId) is { IsRemoved: false })
        {
            string id = Ids.New();
            link.Queue(new() { Id = id, ComputerId = runnerId, Job = job(id) });
        }
    }

    private void Control(SuiteState suite, JobData job, RunnerJobKind kind, string? text, string? id = null, IReadOnlyList<RunnerAttachment>? attachments = null)
    {
        id ??= Ids.New();
        link.Queue(new()
        {
            Id = id,
            ComputerId = job.ComputerId!,
            Job = new()
            {
                Id = id,
                Kind = kind,
                TargetJobId = job.Id,
                SuiteId = suite.Id,
                ProductId = "",
                ProductFolder = "",
                CopyKey = "",
                Prompt = text,
                Attachments = attachments ?? [],
            },
        });
    }
}
