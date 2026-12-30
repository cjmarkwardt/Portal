namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// One conversation through Live AI. Every message but the last is a status update; the last is the summary. A message is
/// reported as soon as more follows it, as only then is it known not to be the last.
/// </summary>
/// <param name="session">The session.</param>
/// <param name="sink">Is told what happens.</param>
/// <param name="preamble">What the conversation does not hold and needs, to give with the first prompt.</param>
/// <param name="isAside">Whether to ask in a copy of the conversation, leaving the conversation as it is.</param>
/// <param name="closed">Is called when the session is disposed.</param>
/// <param name="reread">Reads every limit of the subscription anew, or null where it has none.</param>
internal sealed class LiveAiSession(IPromptSession session, IEngineSink sink, string? preamble, bool isAside, Func<Task> closed, Func<CancellationToken, Task<IReadOnlyList<UsageWindow>?>>? reread = null) : IEngineSession, IObserver<PromptEvent>
{
    private readonly string pause = "Pause now: stop at the next safe point, start nothing new, say briefly where you are and end your reply. If anything of the work is still to be done, end the reply with a line that says only PAUSED.";

    private readonly Regex limit = new("usage limit|rate limit|limit reached|hit your limit|quota|\\b429\\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Some models write the line although there is nothing they cannot do, such as "CANNOT: none".
    private readonly Regex nothing = new(@"^[*`<]*(none|nothing|n/?a|no|-)?[*`>.]*(\s*\(.*\))?\.?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly TimeSpan patience = TimeSpan.FromSeconds(2);

    private readonly TaskCompletionSource cut = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly Lock gate = new();

    private TaskCompletionSource? finished;

    private bool isWorking;

    private bool isPausing;

    private bool isCut;

    private string? message;

    private bool isReported;

    private string? failure;

    private IReadOnlyList<UsageWindow> windows = [];

    private string? earlier = preamble;

    /// <inheritdoc />
    public async Task<EngineOutcome> Run(string prompt, IReadOnlyList<JobAttachment> attachments, CancellationToken cancellation = default)
    {
        string text = earlier is { Length: > 0 } ? $"{earlier}\n\n{prompt}" : prompt;
        earlier = null;
        PromptSendOptions options = new() { Attachments = await Images(attachments, cancellation) };

        if (isAside)
        {
            string answer = await session.Request(text, new PromptRequestOptions { Mode = PromptRequestMode.Fork, Attachments = options.Attachments }, cancellation);
            return new EngineOutcome { Kind = EngineOutcomeKind.Completed, Text = answer };
        }

        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        lock (gate)
        {
            (finished, isWorking, message, isReported, failure) = (done, false, null, false, null);

            if (isCut)
            {
                return new EngineOutcome { Kind = EngineOutcomeKind.Paused };
            }
        }

        using IDisposable watching = session.Subscribe(this);
        await session.Send(text, options, cancellation);

        try
        {
            await Task.WhenAny(done.Task, cut.Task).WaitAsync(cancellation);

            // An interrupted AI usually ends at once. One that does not is not waited for: closing the session ends it.
            if (!done.Task.IsCompleted)
            {
                await Task.WhenAny(done.Task, Task.Delay(patience, cancellation));
                cancellation.ThrowIfCancellationRequested();
            }
        }
        catch (OperationCanceledException)
        {
            await session.Interrupt(CancellationToken.None);
            throw;
        }

        EngineOutcome outcome = Outcome();

        // What is reported during work names no secondary limit, so which one is full has to be asked.
        if (outcome.Kind == EngineOutcomeKind.LimitReached && reread is not null && await reread(cancellation) is { } fresh)
        {
            sink.Usage(0, fresh);
        }

        return outcome;
    }

    /// <inheritdoc />
    public async Task Send(string text, IReadOnlyList<JobAttachment> attachments, CancellationToken cancellation = default)
        => await session.Send(text, new PromptSendOptions { Attachments = await Images(attachments, cancellation) }, cancellation);

    /// <inheritdoc />
    public async Task Pause(bool hard, CancellationToken cancellation = default)
    {
        lock (gate)
        {
            isPausing = true;
            isCut |= hard;
        }

        if (hard)
        {
            cut.TrySetResult();
            await Task.WhenAny(session.Interrupt(cancellation), Task.Delay(patience, cancellation));
        }
        else
        {
            await session.Send(pause, cancellation: cancellation);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        session.Dispose();
        await session.DisposeAsync();
        await closed();
    }

    /// <inheritdoc />
    public void OnNext(PromptEvent value)
    {
        string? status = null;

        if (value is PromptToolCallEvent or PromptMessageEvent or PromptThinkingEvent or PromptDeltaEvent)
        {
            sink.Accepted();
        }

        lock (gate)
        {
            switch (value)
            {
                case PromptStateEvent state when state.State != PromptSessionState.Waiting:
                    isWorking = true;
                    break;
                case PromptStateEvent when isWorking:
                    finished?.TrySetResult();
                    break;
                case PromptMessageEvent said when said.Text.Trim().Length > 0:
                    (status, message, isReported) = (isReported ? null : message, said.Text.Trim(), false);
                    break;
                // It stays the summary should nothing else be said.
                case PromptToolCallEvent when !isReported:
                    (status, isReported) = (message, message is not null);
                    break;
                case PromptFailureEvent failed:
                    failure = failed.Message;
                    break;
                case PromptWindowsEvent reported:
                    windows = LiveAiEngine.Windows(reported.Windows);
                    break;
            }
        }

        if (status is not null)
        {
            sink.Status(status);
        }

        if (value is PromptUsageEvent used)
        {
            sink.Usage(used.Usage.InputTokens + used.Usage.OutputTokens, windows);
        }
        else if (value is PromptWindowsEvent)
        {
            sink.Usage(0, windows);
        }
    }

    /// <inheritdoc />
    public void OnError(Exception error)
    {
        lock (gate)
        {
            failure = error.Message;
            finished?.TrySetResult();
        }
    }

    /// <inheritdoc />
    public void OnCompleted()
    {
        lock (gate)
        {
            finished?.TrySetResult();
        }
    }

    private EngineOutcome Outcome()
    {
        lock (gate)
        {
            if (isCut)
            {
                return new EngineOutcome { Kind = EngineOutcomeKind.Paused, Text = message ?? "" };
            }

            if (failure is not null)
            {
                UsageWindow? full = windows.FirstOrDefault(window => window.Percent >= 100);
                return full is not null || limit.IsMatch(failure)
                    ? new EngineOutcome { Kind = EngineOutcomeKind.LimitReached, Text = failure, ResetsAt = full?.Resets }
                    : new EngineOutcome { Kind = EngineOutcomeKind.Failed, Text = failure };
            }

            List<string> lines = [.. (message ?? "Done.").Split('\n')];

            string? cannot = lines.Find(line => line.StartsWith("CANNOT:", StringComparison.Ordinal))?["CANNOT:".Length..].Trim();
            lines.RemoveAll(line => line.StartsWith("CANNOT:", StringComparison.Ordinal));

            if (cannot is not null && !nothing.IsMatch(cannot))
            {
                return new EngineOutcome { Kind = EngineOutcomeKind.Failed, Text = cannot, IsRefusal = true };
            }

            bool isLeft = lines.RemoveAll(line => line.Trim().Trim('*', '`', '.') == "PAUSED") > 0;
            return new EngineOutcome { Kind = isPausing && isLeft ? EngineOutcomeKind.Paused : EngineOutcomeKind.Completed, Text = string.Join('\n', lines).Trim() };
        }
    }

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
