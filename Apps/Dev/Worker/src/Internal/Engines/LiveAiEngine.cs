namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Claude Code, Codex, GitHub Copilot and local models through Live AI, their processes on this computer and their tools confined to the
/// job's environment. Which conversation is whose is kept as labels of Live AI's sessions.
/// </summary>
/// <param name="prompters">Live AI.</param>
/// <param name="places">Where the AI's tools run.</param>
/// <param name="images">What images are made with.</param>
internal sealed class LiveAiEngine(IPrompters prompters, IWorkplaces places, IImageServices images) : IEngine
{
    /// <summary>Gets the label of a session that answers a question and is deleted after it.</summary>
    public static string QuestionLabel { get; } = "question";

    /// <summary>Gets the label that names the sign-in a session uses.</summary>
    public static string SignInLabel { get; } = "login";

    /// <summary>Gets the usage windows as Dev reports them.</summary>
    /// <param name="windows">Those of Live AI.</param>
    /// <returns>Those of Dev.</returns>
    public static IReadOnlyList<UsageWindow> Windows(IReadOnlyList<PromptWindow> windows)
        => [.. windows.Select(window => new UsageWindow
        {
            Name = window.Name,
            Percent = Math.Round(window.Used * 100, 1),
            Resets = window.ResetsAt,
            Length = window.Length,
            Scope = window.Scope,
        })];

    private readonly string changeLabel = "change";

    private readonly string engineLabel = "engine";

    private readonly TimeSpan rereadLimit = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    public async Task<IEngineSession> Open(EngineTask task, IEngineSink sink, CancellationToken cancellation = default)
    {
        IDisposable? place = task.Environment is { } environment ? places.Enter(environment) : null;
        try
        {
            if (await Running(task, cancellation) is { } model)
            {
                sink.Runs(model);
            }

            (IPromptSession session, IReadOnlyList<string> notes) = await Load(task, task.MayMakeImages ? images.Forward(task.Images!, sink) : null, cancellation);
            Equip(session, task);

            return new LiveAiSession(session, sink, notes, task.Asks, ending => Reread(task.Engine, ending), () => place?.Dispose(), task.ConfirmsPrompts, new HelperWatch(session, task.Helpers, Reread, sink));
        }
        catch
        {
            place?.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<EngineAnswer> Ask(EngineTask task, string prompt, AnswerShape? shape = null, Action<bool>? waiting = null, CancellationToken cancellation = default)
    {
        using IDisposable? place = task.Environment is { } environment ? places.Enter(environment) : null;
        PromptResult result;
        IReadOnlyList<UsageWindow> windows = [];
        IHelperWatch helpers;
        string? id = null;
        string? model = null;
        try
        {
            model = await Running(task, cancellation);
            (IPromptSession session, IReadOnlyList<string> notes) = await Load(task, null, cancellation);
            id = session.Id;
            helpers = new HelperWatch(session, task.Helpers, Reread);
            await using (helpers)
            {
                Equip(session, task);
                IPromptWork work = session.Start(prompt, new() { Notes = notes, Schema = shape?.Schema, AllowedValues = shape is { Allowed.Count: > 0 } ? shape.Allowed : null });
                bool isWaiting = false;
                await foreach (PromptEvent happened in work.Events(cancellation))
                {
                    windows = happened is PromptWindowsEvent reported ? Windows(reported.Windows) : windows;
                    if (happened is not PromptInputEvent && happened is PromptWaitingEvent != isWaiting)
                    {
                        isWaiting = !isWaiting;
                        waiting?.Invoke(isWaiting);
                    }
                }

                result = await work.Result.WaitAsync(cancellation);
            }
        }
        catch (PromptException exception)
        {
            return Refused(exception.Failure) with { Model = model };
        }
        finally
        {
            if (task.Kind != EngineTaskKind.Chat && id is not null)
            {
                await Drop(Prompter(task), id);
            }
        }

        EngineAnswer answer = result switch
        {
            { Failure: { } failure } => Refused(failure),
            { End: PromptEnd.Answered } => new() { Text = (shape is null ? result.LastMessage : result.Text) ?? result.Text },
            _ => new() { Problem = "The AI did not answer." },
        };
        if (answer.IsLimit && await Reread(task.Engine, cancellation) is { } fresh)
        {
            windows = fresh;
        }

        // What helpers used is in no usage of the answer.
        (long own, IReadOnlyList<UsageWindow> ownWindows) = helpers.Own;
        return answer with { Model = model, Tokens = result.Usage.InputTokens + result.Usage.OutputTokens + own, Windows = windows.Count > 0 ? windows : ownWindows, HelperUses = helpers.Uses };
    }

    /// <inheritdoc />
    public async Task<ModelList> Models(ListProviderModels request, CancellationToken cancellation = default)
    {
        ProviderKind provider = request.Provider;
        EngineSpec engine = new() { EngineId = "list", Provider = provider, ApiKey = request.ApiKey, SignIn = request.SignIn, Address = request.Address, Server = request.Server, ServerCommand = request.ServerCommand, IsOnePromptAtATime = true };
        IPrompter prompter = prompters.For(engine);
        PromptSetup setup = prompters.Setup(engine);
        PromptModelList choices;
        try
        {
            if (provider != ProviderKind.Local)
            {
                PromptToolStatus status = await prompter.GetStatus(setup, cancellation);
                if (status is { Failure: { } failure } && failure.Kind != PromptFailureKind.Authentication)
                {
                    return new() { Problem = failure.Kind == PromptFailureKind.ToolMissing && !status.IsInstalled ? $"{provider} is not installed on {request.Place}." : $"The models of {provider} could not be read on {request.Place}. {failure.Message}" };
                }

                if (status.IsSignedIn != true)
                {
                    return new() { Problem = $"{provider} is not logged in on {request.Place}." };
                }
            }

            choices = await prompter.ListModels(setup, cancellation);
        }
        catch (PromptException exception)
        {
            return new()
            {
                Problem = exception.Failure.Kind == PromptFailureKind.Connection && provider == ProviderKind.Local ? $"The model server does not answer on {request.Place}."
                    : exception.Failure.Kind == PromptFailureKind.Authentication ? $"{provider} is not logged in on {request.Place}."
                    : $"The models of {provider} could not be read on {request.Place}. {exception.Failure.Message}",
            };
        }

        // Live AI gives a list of its own when the tool cannot be asked.
        if (!choices.IsFromTool)
        {
            return new() { Problem = $"The models of {provider} could not be read on {request.Place}." };
        }

        if (provider == ProviderKind.Local)
        {
            return new()
            {
                Models = [.. choices.Models.Select(model => new ModelOption { Name = model.Id })],
                Problem = choices.Models.Count > 0 ? null : $"The model server on {request.Place} has no models.",
            };
        }

        List<ModelOption> models = [];
        foreach (PromptModelChoice choice in choices.Models)
        {
            models.Add(new() { Name = choice.Id, Efforts = choice.Latest.Efforts });

            // The newest is listed here too, so that a model can be kept at it when a newer one comes.
            models.AddRange(choice.Versions.Where(version => version.Number is not null).Select(version => new ModelOption { Name = $"{choice.Id} {version.Number}", Efforts = version.Efforts }));
        }

        Dictionary<string, string> general = [];
        foreach (string choice in GeneralChoice.Models)
        {
            if (await Resolved(prompter, setup, choice, cancellation) is { } model)
            {
                general[choice] = model;
            }
        }

        return new() { Models = models, General = general };
    }

    /// <inheritdoc />
    public async Task<ConnectorList> Connectors(ListConnectors request, CancellationToken cancellation = default)
    {
        try
        {
            IReadOnlyList<PromptConnector> connectors = await prompters.For().Accounts.ListConnectors(prompters.Setup(new() { EngineId = "list", Provider = request.Provider, SignIn = request.SignIn }), cancellation);
            return new() { Connectors = [.. connectors.Select(connector => new EngineConnector { Id = connector.Id, Name = connector.Name, IsUsable = connector.IsUsable })] };
        }
        catch (PromptException exception)
        {
            return new() { Problem = $"The connectors of {request.Provider} could not be read on {request.Place}. {exception.Failure.Message}" };
        }
    }

    /// <inheritdoc />
    public async Task<EngineUsage> Usage(EngineSpec engine, CancellationToken cancellation = default)
    {
        if (engine is not { Provider: not ProviderKind.Local, ApiKey: null })
        {
            return new();
        }

        try
        {
            return new() { Windows = Windows(await prompters.For(engine).GetWindows(prompters.Setup(engine), cancellation)) };
        }
        catch (PromptException exception)
        {
            // Being logged out is ordinary, not a fault of the worker's to log.
            throw new WorkerException(exception.Failure.Message);
        }
    }

    /// <inheritdoc />
    public async Task Forget(string changeId, CancellationToken cancellation = default)
    {
        if (!prompters.HasSessions)
        {
            return;
        }

        IPrompter prompter = prompters.For();
        foreach (PromptSessionInfo session in (await prompter.List(cancellation)).Where(session => session.Labels.GetValueOrDefault(changeLabel) == changeId))
        {
            await Drop(prompter, session.Id);
        }
    }

    // Opens the conversation there is, moved to where the work is and to what the engine uses now, or a new one.
    private async Task<(IPromptSession Session, IReadOnlyList<string> Notes)> Load(EngineTask task, PromptImageSetup? made, CancellationToken cancellation)
    {
        IPrompter prompter = Prompter(task);
        PromptSetup setup = prompters.Setup(task.Engine) with { WorkspacePath = task.Environment?.Folder };
        bool isKept = task.Kind is EngineTaskKind.Work or EngineTaskKind.Chat;
        PromptSessionOptions options = Options(task) with
        {
            ImageGeneration = made,
            Labels = new Dictionary<string, string>((((string Name, string? Value)[])
                [
                    (changeLabel, isKept ? task.ChangeId.AsId() : null),
                    (engineLabel, isKept ? task.Engine.EngineId.AsId() : null),
                    (QuestionLabel, isKept ? null : "1"),
                    (SignInLabel, task.Engine.ApiKey is null ? task.Engine.SignIn : null),
                ])
                .Where(label => label.Value is not null)
                .Select(label => KeyValuePair.Create(label.Name, label.Value!))),
        };
        string? kept = isKept
            ? (await prompter.List(cancellation)).FirstOrDefault(session => session.Labels.GetValueOrDefault(changeLabel) == task.ChangeId && session.Labels.GetValueOrDefault(engineLabel) == task.Engine.EngineId)?.Id
            : null;
        PromptOpened opened;
        try
        {
            opened = await prompter.LoadOrCreate(kept, setup, options, cancellation);
        }
        catch (PromptException exception) when (kept is not null && exception.Failure.Kind != PromptFailureKind.WrongState)
        {
            // One that cannot be gone on with is begun anew, and let go of only once there is another.
            opened = await prompter.LoadOrCreate(null, setup, options, cancellation);
            await Drop(prompter, kept);
        }

        // A conversation that goes on has its own memory, and needs only what happened without it.
        string? earlier = opened.IsNew
            ? task.History is { Length: > 0 } history ? $"What was said before:\n{history}" : null
            : task.Missed is { Length: > 0 } missed ? $"{(task.Kind == EngineTaskKind.Chat ? "This conversation went on with another AI since your last answer" : "Work on this change went on elsewhere since you last did some. What was asked and done there")}:\n{missed}" : null;
        return (opened.Session, earlier is null ? task.Notes : [earlier, .. task.Notes]);
    }

    // A model server that takes one prompt at a time is held to it for helpers too, and each local engine says how its
    // server is started.
    private IPrompter Prompter(EngineTask task)
    {
        EngineSpec[] local = [.. task.Helpers.Select(helper => helper.Engine).Append(task.Engine).Where(engine => engine.Provider == ProviderKind.Local)];
        bool isHeld = local.Any(engine => engine.IsOnePromptAtATime);
        IPrompter? prompter = null;
        foreach (EngineSpec engine in local)
        {
            prompter = prompters.For(engine with { IsOnePromptAtATime = isHeld });
        }

        return prompter ?? prompters.For(task.Engine);
    }

    private void Equip(IPromptSession session, EngineTask task)
    {
        foreach (PromptTool tool in task.Journals?.Tools ?? [])
        {
            session.Transient.Tools.Add(tool);
        }
    }

    // Nothing is lost to a conversation that cannot be deleted, such as one its tool no longer has.
    private async Task Drop(IPrompter prompter, string id)
    {
        try
        {
            await prompter.Delete(id, CancellationToken.None);
        }
        catch (PromptException)
        {
        }
    }

    private EngineAnswer Refused(PromptFailure failure)
        => new()
        {
            Problem = failure.IsLimit ? "The text engine is at its usage limit." : failure.Message,
            IsLimit = failure.IsLimit,
            IsUnavailable = failure.IsUnavailable,
        };

    // What is reported during work names no secondary limit, so which one is full has to be asked.
    private async Task<IReadOnlyList<UsageWindow>?> Reread(EngineSpec engine, CancellationToken cancellation)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(rereadLimit);
        try
        {
            return (await Usage(engine, limit.Token)).Windows is { Count: > 0 } windows ? windows : null;
        }
        catch (Exception exception) when (exception is PromptException || (exception is OperationCanceledException && !cancellation.IsCancellationRequested))
        {
            return null;
        }
    }

    private PromptSessionOptions Options(EngineTask task)
        => new()
        {
            TempFolder = task.MayRunCommands ? task.Environment!.TempFolder : null,
            Model = task.Engine.Provider == ProviderKind.Local ? null : Target(task.Engine.Model),
            Effort = EffortOf(task.Engine),
            Instructions = task.Instructions.Length > 0 ? task.Instructions : null,
            IsShellAllowed = task.MayRunCommands,
            IsSystemAccessAllowed = false,
            IsWorkspaceWriteAllowed = task.MayRunCommands,
            IsWebAllowed = task.MayUseWeb,
            IsImageGenerationAllowed = task.MayMakeImages,
            IsImageEditingAllowed = task is { MayMakeImages: true, Images.MayEdit: true },
            // Live AI stores both with the session, so they are said each time, also where there are none.
            Delegation = task.HelpsItself ? PromptDelegation.Open : task.Helpers.Count > 0 ? PromptDelegation.ChoicesOnly : PromptDelegation.Off,
            Helpers = [.. task.Helpers.Select(Helper)],
            StatusInterval = task.StatusInterval ?? Timeout.InfiniteTimeSpan,
            IsReceiptConfirmed = task.ConfirmsPrompts,
        };

    private PromptHelper Helper(HelperSpec helper)
    {
        PromptHelper made = new() { Name = helper.Name, Description = helper.Purpose, Setup = prompters.Setup(helper.Engine) };
        return made with
        {
            Model = helper.Engine.Provider == ProviderKind.Local ? made.Model : Target(helper.Engine.Model),
            Effort = EffortOf(helper.Engine) ?? made.Effort,
        };
    }

    private PromptEffortTarget? EffortOf(EngineSpec engine)
        => engine is { Provider: ProviderKind.Local, Effort: null or "" } ? null : Effort(engine.Effort);

    // Said in full, as a conversation that goes on keeps what it had where nothing is said.
    private PromptModelTarget Target(string? model)
    {
        if (model is null or "" || model.IsGeneral)
        {
            return PromptModelTarget.Capable(Enum.Parse<PromptCapability>((model is null or "" ? GeneralChoice.DefaultModel : model).TrimStart(GeneralChoice.Mark), true));
        }

        ModelOption named = new() { Name = model };
        return PromptModelTarget.Named(named.Family, named.Version);
    }

    private PromptEffortTarget Effort(string? effort)
        => effort is null or "" ? PromptEffort.High
            : effort.IsGeneral ? Enum.Parse<PromptEffort>(effort.TrimStart(GeneralChoice.Mark), true)
            : PromptEffortTarget.Named(effort);

    // What a general choice comes to for this work, which the limits on single models are about.
    private async Task<string?> Running(EngineTask task, CancellationToken cancellation)
        => task.Engine.Provider == ProviderKind.Local || (task.Engine.Model is { Length: > 0 } model && !model.IsGeneral) ? null
            : await Resolved(Prompter(task), prompters.Setup(task.Engine), task.Engine.Model, cancellation);

    // The model by the name it is listed with: its family when that runs its newest version.
    private async Task<string?> Resolved(IPrompter prompter, PromptSetup setup, string? choice, CancellationToken cancellation)
    {
        try
        {
            string id = (await prompter.Resolve(setup, Target(choice), cancellation: cancellation)).ModelId;
            PromptModelList listed = await prompter.ListModels(setup, cancellation);
            return listed.Models.FirstOrDefault(model => model.Id == id || model.Latest.ModelId == id)?.Id
                ?? listed.Models.SelectMany(model => model.Versions.Where(version => version.ModelId == id && version.Number is not null).Select(version => $"{model.Id} {version.Number}")).FirstOrDefault()
                ?? id;
        }
        catch (PromptException)
        {
            // The work itself says what is wrong.
            return null;
        }
    }
}
