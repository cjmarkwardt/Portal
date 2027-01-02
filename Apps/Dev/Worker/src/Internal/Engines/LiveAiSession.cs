namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// One conversation through Live AI. The work is a request mixed into it, so that prompts join it while it is done, and
/// how it ended is the answer. What the AI says meanwhile are status updates, reported as soon as more follows, as the
/// last thing it says only repeats its answer. What it understood of a prompt is reported at once.
/// </summary>
/// <param name="session">The session.</param>
/// <param name="sink">Is told what happens.</param>
/// <param name="notes">What the conversation does not hold and needs, to give with the first prompt.</param>
/// <param name="asks">What the work is to say of itself.</param>
/// <param name="reread">Reads every limit of the subscription anew, where it has any.</param>
/// <param name="closed">Is called when the session is disposed.</param>
/// <param name="confirms">Whether the AI first says what it understood of a prompt.</param>
/// <param name="helpers">Follows the session's helpers and closes it, or null for one without.</param>
internal sealed class LiveAiSession(IPromptSession session, IEngineSink sink, IReadOnlyList<string> notes, WorkAsks asks, Func<CancellationToken, Task<IReadOnlyList<UsageWindow>?>> reread, Action closed, bool confirms = false, IHelperWatch? helpers = null) : IEngineSession
{
    private static TaskCompletionSource Completed()
    {
        TaskCompletionSource completed = new();
        completed.SetResult();
        return completed;
    }

    private readonly string pause = "Pause now: stop at the next safe point, start nothing new and answer how the work stands. If anything of it is still to be done, it is unfinished.";

    private readonly string unsaid = "Your work ended without an answer. Say how it ended. If anything of it is still to be done, it is unfinished.";

    private readonly TimeSpan patience = TimeSpan.FromSeconds(2);

    // Held while input is given, so that none is given to work that has ended.
    private readonly SemaphoreSlim giving = new(1, 1);

    private readonly Lock gate = new();

    private Task<(WorkAnswer? Answer, PromptFailure? Failure)> asked = Task.FromResult<(WorkAnswer?, PromptFailure?)>((null, null));

    private TaskCompletionSource idle = Completed();

    // The tasks handed to helpers and not ended, by the call, or for one in the background by the name of its task.
    private readonly Dictionary<string, HelperTask> handed = [];

    private readonly HashSet<string> background = [];

    // How those in the background ended that did so before their call told the name of the task.
    private readonly Dictionary<string, HelperState> early = [];

    private bool isPausing;

    private bool isCut;

    private bool isEnded;

    private bool isWaiting;

    private string? message;

    private bool isReported;

    private bool isConfirming;

    private string? answering;

    private bool isFurther;

    private PromptFailure? broken;

    private IReadOnlyList<UsageWindow> windows = [];

    private PromptRequestOptions Answering => new()
    {
        AllowedValues = new Dictionary<string, IReadOnlyList<string>>(
            new (string Path, IReadOnlyList<string> Values)[]
            {
                ("end", [WorkAnswer.Done, WorkAnswer.Cannot, WorkAnswer.Unfinished, .. asks.MayReject ? [WorkAnswer.Rejected] : Array.Empty<string>()]),
                ("labels", asks.Labels),
                ("line", asks.Lines),
            }
            .Where(allowed => allowed.Values.Count > 0)
            .Select(allowed => KeyValuePair.Create(allowed.Path, allowed.Values))),
    };

    /// <inheritdoc />
    public async Task<EngineOutcome> Run(string prompt, IReadOnlyList<JobAttachment> attachments, CancellationToken cancellation = default)
    {
        IReadOnlyList<PromptAttachment> images = await Images(attachments, cancellation);
        using IDisposable watching = session.Watch(Take);
        await Give(
            () =>
            {
                if (!isCut)
                {
                    Expect(prompt);
                    Ask(prompt, new() { Attachments = images, Notes = notes });
                }

                return Task.CompletedTask;
            },
            cancellation);

        (WorkAnswer? answer, PromptFailure? failure) = await Ended(cancellation);
        if (!isCut && answer is null && failure?.Kind == PromptFailureKind.InvalidOutput)
        {
            // Work is not taken for done because it stopped, so it is asked once more, by itself.
            (answer, failure) = await Request(unsaid, Answering).WaitAsync(cancellation);
        }

        EngineOutcome outcome = Outcome(answer, failure);
        if (answer is null && message is { } last && !isReported)
        {
            sink.Status(last);
        }

        if (outcome.Kind != EngineOutcomeKind.LimitReached)
        {
            return outcome;
        }

        if (await reread(cancellation) is { } fresh)
        {
            windows = fresh;
            sink.Usage(0, fresh);
        }

        return outcome.ResetsAt is null ? outcome with { ResetsAt = windows.FirstOrDefault(window => window.Percent >= 100)?.Resets } : outcome;
    }

    /// <inheritdoc />
    public async Task Send(string text, IReadOnlyList<JobAttachment> attachments, CancellationToken cancellation = default)
    {
        IReadOnlyList<PromptAttachment> images = await Images(attachments, cancellation);
        await Give(() => isEnded || isCut ? throw new WorkerException("The work has ended.") : Join(text, images, cancellation), cancellation);
    }

    /// <inheritdoc />
    public async Task Pause(bool hard, CancellationToken cancellation = default)
    {
        await Give(
            () =>
            {
                isPausing = true;
                isCut |= hard;
                return hard || isEnded ? Task.CompletedTask : Join(pause, [], cancellation);
            },
            cancellation);
        if (hard)
        {
            await session.Stop(patience, cancellation);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await (helpers ?? (IAsyncDisposable)session).DisposeAsync();
        closed();
    }

    private async Task Give(Func<Task> give, CancellationToken cancellation)
    {
        await giving.WaitAsync(cancellation);
        try
        {
            await give();
        }
        finally
        {
            giving.Release();
        }
    }

    // What comes after the answer makes another one due.
    private Task Join(string text, IReadOnlyList<PromptAttachment> images, CancellationToken cancellation)
    {
        PromptSendOptions options = new() { Attachments = images };
        Expect(text);
        if (!asked.IsCompleted)
        {
            return session.Send(text, options, cancellation);
        }

        Ask(text, options);
        return Task.CompletedTask;
    }

    // To be told to pause is no prompt of anyone's.
    private void Expect(string text)
    {
        lock (gate)
        {
            isConfirming = confirms && text != pause;
        }
    }

    private void Ask(string text, PromptSendOptions options)
    {
        lock (gate)
        {
            (answering, isFurther, broken) = (null, false, null);
        }

        asked = Request(text, Answering with { Mode = PromptRequestMode.Mixed, Attachments = options.Attachments, Notes = options.Notes });
    }

    private async Task<(WorkAnswer? Answer, PromptFailure? Failure)> Request(string text, PromptRequestOptions options)
    {
        try
        {
            return (await session.Request<WorkAnswer>(text, options), null);
        }
        catch (PromptException exception)
        {
            return (null, exception.Failure);
        }
    }

    // Waits for the answer and for all the AI goes on doing after it, as more may have been asked meanwhile.
    private async Task<(WorkAnswer? Answer, PromptFailure? Failure)> Ended(CancellationToken cancellation)
    {
        while (true)
        {
            Task<(WorkAnswer? Answer, PromptFailure? Failure)> latest = asked;
            (WorkAnswer? Answer, PromptFailure? Failure) end = await latest.WaitAsync(cancellation);
            Task resting;
            lock (gate)
            {
                resting = idle.Task;
            }

            await resting.WaitAsync(cancellation);
            await Give(
                () =>
                {
                    isEnded = asked == latest && session.State == PromptSessionState.Waiting;
                    return Task.CompletedTask;
                },
                cancellation);
            if (isEnded)
            {
                lock (gate)
                {
                    // An answer says nothing of work begun after it, which ended by itself.
                    return end.Answer is null || !isFurther ? end : (null, broken ?? new() { Kind = PromptFailureKind.InvalidOutput, Message = "" });
                }
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), cancellation);
        }
    }

    private void Take(PromptEvent value)
    {
        List<string> told = [];
        bool isTurned;

        if (value is PromptToolCallEvent or PromptMessageEvent or PromptThinkingEvent or PromptDeltaEvent)
        {
            sink.Accepted();
        }

        lock (gate)
        {
            // What the session says of itself and of its input also comes while the prompt waits.
            isTurned = value is not (PromptStateEvent or PromptInputEvent or PromptTaskEvent or PromptHelperEvent) && value is PromptWaitingEvent != isWaiting;
            isWaiting ^= isTurned;

            if (value is PromptToolCallEvent { Server: "liveai", Name: "respond" })
            {
                (answering, isFurther, broken) = (value.Work, false, null);
            }
            else if (answering is not null && value.Work is { } work && work != answering && value is PromptToolCallEvent or PromptFailureEvent)
            {
                isFurther = true;
                broken = (value as PromptFailureEvent)?.Failure;
            }

            switch (value)
            {
                case PromptStateEvent { State: PromptSessionState.Waiting }:
                    idle.TrySetResult();
                    break;
                case PromptStateEvent when idle.Task.IsCompleted:
                    idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    break;
                case PromptMessageEvent said when said.Text.Trim().Length > 0:
                    if (message is not null && !isReported)
                    {
                        told.Add(message);
                    }

                    (message, isReported, isConfirming) = (said.Text.Trim(), isConfirming, false);
                    if (isReported)
                    {
                        told.Add(message);
                    }

                    break;
                // Answering is not going on with the work.
                case PromptToolCallEvent { Server: "liveai", Name: "respond" }:
                    break;
                case PromptToolCallEvent:
                    if (message is not null && !isReported)
                    {
                        told.Add(message);
                        isReported = true;
                    }

                    // An AI that sets to work at once confirms nothing.
                    isConfirming = false;
                    break;
                case PromptWindowsEvent reported:
                    windows = LiveAiEngine.Windows(reported.Windows);
                    break;
            }
        }

        if (isTurned)
        {
            sink.Waiting(value is PromptWaitingEvent);
        }

        told.ForEach(sink.Status);
        Hand(value);

        if (value is PromptUsageEvent used)
        {
            sink.Usage(used.Usage.InputTokens + used.Usage.OutputTokens, windows);
        }
        else if (value is PromptWindowsEvent)
        {
            sink.Usage(0, windows);
        }
    }

    // Tells of tasks handed to helpers. One in the background has ended only once its task has, not its call.
    private void Hand(PromptEvent value)
    {
        switch (value)
        {
            case PromptToolCallEvent { Server: "liveai", Name: "delegate" } call when Text(call.Input, "task") is { } text:
                handed[call.Id] = new() { Id = call.Id, Name = Text(call.Input, "helper"), Text = text, State = HelperState.Working };
                if (call.Input.TryGetProperty("background", out JsonElement behind) && behind.ValueKind == JsonValueKind.True)
                {
                    background.Add(call.Id);
                }

                sink.Handed(handed[call.Id]);
                break;
            case PromptToolResultEvent result when handed.Remove(result.Id, out HelperTask? task):
                if (!background.Remove(result.Id) || result.IsError)
                {
                    sink.Handed(task with { State = result.IsError ? HelperState.Failed : HelperState.Done, Problem = result.IsError ? result.Output : null });
                }
                else if (Regex.Match(result.Output, @"\btask-\d+\b") is { Success: true } named)
                {
                    if (early.Remove(named.Value, out HelperState state))
                    {
                        sink.Handed(task with { State = state });
                    }
                    else
                    {
                        handed[named.Value] = task;
                    }
                }

                break;
            case PromptTaskEvent { IsHelper: true } ended:
                HelperState outcome = ended.Outcome switch
                {
                    PromptTaskOutcome.Finished => HelperState.Done,
                    PromptTaskOutcome.Stopped => HelperState.Stopped,
                    _ => HelperState.Failed,
                };
                if (handed.Remove(ended.Id, out HelperTask? left))
                {
                    sink.Handed(left with { State = outcome });
                }
                else
                {
                    early[ended.Id] = outcome;
                }

                break;
        }
    }

    private string? Text(JsonElement input, string name)
        => input.ValueKind == JsonValueKind.Object && input.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString()!.Trim() is { Length: > 0 } text ? text : null;

    private EngineOutcome Outcome(WorkAnswer? answer, PromptFailure? failure)
    {
        if (isCut)
        {
            return new() { Kind = EngineOutcomeKind.Paused };
        }

        if (answer is null)
        {
            return failure is null or { Kind: PromptFailureKind.InvalidOutput }
                ? isPausing ? new() { Kind = EngineOutcomeKind.Paused } : Failed("The AI did not say how the work ended.")
                : new() { Kind = failure.IsLimit ? EngineOutcomeKind.LimitReached : EngineOutcomeKind.Failed, Text = failure.Message, ResetsAt = failure.ResetsAt, IsUnavailable = failure.IsUnavailable };
        }

        string summary = answer.Summary.Trim();
        string reason = answer.Reason?.Trim() is { Length: > 0 } given ? given : summary;
        if (answer.End == WorkAnswer.Unfinished)
        {
            return isPausing ? new() { Kind = EngineOutcomeKind.Paused } : Failed(reason.Length > 0 ? reason : "The AI stopped before the work was done.");
        }

        if (answer.End == WorkAnswer.Cannot)
        {
            return Failed(reason.Length > 0 ? reason : "The AI cannot finish the work.");
        }

        WorkReport report = new() { Title = answer.Title, Labels = answer.Labels, Line = answer.Line };
        return answer.End == WorkAnswer.Rejected
            ? Failed($"Rejected: {reason}") with { Report = report with { Rejection = reason.Length > 0 ? reason : "No reason was given." } }
            : new() { Kind = EngineOutcomeKind.Completed, Text = summary.Length > 0 ? summary : "Done.", Report = report };
    }

    private EngineOutcome Failed(string text)
        => new() { Kind = EngineOutcomeKind.Failed, Text = text };

    private async Task<IReadOnlyList<PromptAttachment>> Images(IReadOnlyList<JobAttachment> attachments, CancellationToken cancellation)
    {
        List<PromptAttachment> images = [];

        foreach (JobAttachment attachment in attachments.Where(item => Path.GetExtension(item.Name).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp"))
        {
            if (new FileInfo(attachment.Path) is { Exists: true, Length: <= 5 * 1024 * 1024 })
            {
                images.Add((await PromptAttachment.FromFile(attachment.Path, cancellation)) with { Name = attachment.Name });
            }
        }

        return images;
    }
}
