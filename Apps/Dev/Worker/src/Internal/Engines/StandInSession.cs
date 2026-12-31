namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// One conversation with the stand-in engine.
/// </summary>
/// <param name="task">What it does.</param>
/// <param name="sink">Is told what happens.</param>
/// <param name="files">Keeps the conversation.</param>
/// <param name="path">Where it is kept.</param>
internal sealed class StandInSession(EngineTask task, IEngineSink sink, IDataFiles files, string path) : IEngineSession
{
    private readonly string[] directives = ["write", "append", "delete", "run", "status", "say", "sleep", "fail", "limit", "compat", "tokens"];

    private readonly SemaphoreSlim gate = new(1, 1);

    private readonly CancellationTokenSource interruption = new();

    private StandInState state = new();

    private bool isPausing;

    private bool isEnded;

    /// <inheritdoc />
    public async Task<EngineOutcome> Run(string prompt, IReadOnlyList<JobAttachment> attachments, CancellationToken cancellation = default)
    {
        state = files.Read<StandInState>(path) ?? new StandInState();

        switch (task.Kind)
        {
            case EngineTaskKind.Question:
                // A runner is asked all of these the same way, so only what is asked tells them apart.
                return Completed(prompt.StartsWith("Describe this report", StringComparison.Ordinal) ? Title(prompt)
                    : prompt.StartsWith("Write a short high-level bulleted summary", StringComparison.Ordinal) ? Highlights(prompt)
                    : "NEW-LABEL: Chore | #64748b | The stand-in always suggests this.");
            case EngineTaskKind.Help:
                return Completed($"The stand-in's answer to: {prompt.Split('\n').Last(line => line.Trim().Length > 0)}");
            case EngineTaskKind.Title:
                return Completed(Title(prompt));
            case EngineTaskKind.Summary:
                IEnumerable<string> earlier = Conversation().Select(First);
                return Completed($"Summary of the conversation: {string.Join("; ", earlier)}");
            case EngineTaskKind.Highlights:
                return Completed(Highlights(prompt));
            default:
                // A runner sends merges, updates and fixes as work like any other, so only what is asked tells them apart.
                if (prompt.Contains("This change is being merged into its line.", StringComparison.Ordinal)
                    || prompt.Contains("This change is being brought up to date:", StringComparison.Ordinal))
                {
                    sink.Accepted();
                    return await Merge(prompt, cancellation);
                }

                if (prompt.StartsWith("Before version ", StringComparison.Ordinal))
                {
                    sink.Accepted();
                    return await Fix(cancellation);
                }

                await gate.WaitAsync(cancellation);

                try
                {
                    // Interrupted work goes on where it was; a new prompt replaces whatever was left of an earlier one.
                    if (!task.Continue)
                    {
                        state = new StandInState { Prompts = state.Prompts };
                        state.Prompts.Add(prompt);
                    }

                    state.Pending.AddRange(Parse(prompt));
                    await Save(cancellation);
                }
                finally
                {
                    gate.Release();
                }

                sink.Accepted();
                return await Carry(cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Send(string text, IReadOnlyList<JobAttachment> attachments, CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);

        try
        {
            if (isEnded)
            {
                throw new WorkerException("The work has ended.");
            }

            state.Prompts.Add(text);
            state.Pending.AddRange(Parse(text));
            await Save(cancellation);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task Pause(bool hard, CancellationToken cancellation = default)
    {
        isPausing = true;

        if (hard)
        {
            await interruption.CancelAsync();
        }
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;

    // What asks for the title comes first, then a blank line, then the report.
    private string Title(string prompt)
    {
        string report = prompt.Split("\n\n", 2) is [_, string rest] && rest.Trim().Length > 0 ? rest : prompt;
        string first = First(report);
        return first.Length > 60 ? first[..60] : first;
    }

    // What people wrote reaches it quoted, under lines that say who did.
    private string Unquoted(string line)
        => line.Trim() is var text && text.StartsWith("> ", StringComparison.Ordinal) ? text[2..].Trim() : text;

    private string First(string text)
    {
        string[] lines = text.Split('\n');
        string[] quoted = [.. lines.Where(line => line.StartsWith("> ", StringComparison.Ordinal))];
        return (quoted.Length > 0 ? quoted : lines).Select(Unquoted).FirstOrDefault(line => line.Length > 0) ?? "";
    }

    private string Highlights(string prompt)
        => string.Join('\n', prompt.Split('\n').Where(line => line.StartsWith("- ", StringComparison.Ordinal)));

    private EngineOutcome Completed(string text)
        => new() { Kind = EngineOutcomeKind.Completed, Text = text };

    private List<string> Parse(string prompt)
        => [.. prompt.Split('\n').Select(Unquoted).Where(line => directives.Contains(line.Split(' ')[0]))];

    // A merge has a conversation of its own, apart from the change's, which is what is judged.
    private IEnumerable<string> Conversation()
        => files.List($"standin/{(task.ChangeId.EndsWith("-merge", StringComparison.Ordinal) ? task.ChangeId[..^"-merge".Length] : task.ChangeId)}").SelectMany(file => files.Read<StandInState>(file)?.Prompts ?? []);

    private string Folder()
        => Path.Combine(task.Environment!.Folder, task.Product);

    private Task Save(CancellationToken cancellation)
        => files.Write(path, state, cancellation);

    // The conflicted files are named at the end of the line that says they have markers.
    private IReadOnlyList<string> Conflicts(string prompt)
        => prompt.Split('\n').FirstOrDefault(line => line.StartsWith("Both sides altered these files", StringComparison.Ordinal)) is { } line
            ? line[(line.LastIndexOf(": ", StringComparison.Ordinal) + 2)..].Trim().Split(", ")
            : [];

    private async Task<EngineOutcome> Fix(CancellationToken cancellation)
    {
        string fix = Path.Combine(Folder(), ".standin-fix");

        if (!File.Exists(fix))
        {
            return new EngineOutcome { Kind = EngineOutcomeKind.Failed, Text = "The stand-in cannot fix this." };
        }

        state = new StandInState { Prompts = state.Prompts, Pending = Parse(await File.ReadAllTextAsync(fix, cancellation)) };
        File.Delete(fix);
        return await Carry(cancellation);
    }

    private async Task<EngineOutcome> Merge(string prompt, CancellationToken cancellation)
    {
        if (Conversation().SelectMany(prompt => prompt.Split('\n')).Any(line => Unquoted(line) == "unresolvable"))
        {
            return new EngineOutcome { Kind = EngineOutcomeKind.Failed, Text = "The conflict cannot be resolved.", IsRefusal = true };
        }

        // Instructions for merging such as "reject secret" turn away a change whose conversation has that line.
        string[] banned = [.. task.Instructions.Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith("reject ", StringComparison.Ordinal)).Select(line => line["reject ".Length..])];
        if (Conversation().SelectMany(prompt => prompt.Split('\n')).Select(Unquoted).FirstOrDefault(line => banned.Any(word => line.Contains(word, StringComparison.Ordinal))) is { } found)
        {
            return Completed($"REJECT: It has the line \"{found}\".");
        }

        foreach (string conflict in Conflicts(prompt))
        {
            string file = Path.Combine(Folder(), conflict);

            if (!File.Exists(file))
            {
                continue;
            }

            StringBuilder merged = new();
            bool isInside = false;

            foreach (string line in Regex.Split(await File.ReadAllTextAsync(file, cancellation), "(?<=\n)"))
            {
                if (line.StartsWith("<<<<<<< ", StringComparison.Ordinal))
                {
                    isInside = true;
                }
                else if (isInside && line.TrimEnd() == "=======")
                {
                }
                else if (isInside && line.StartsWith(">>>>>>> ", StringComparison.Ordinal))
                {
                    isInside = false;
                }
                else
                {
                    merged.Append(line);
                }
            }

            await File.WriteAllTextAsync(file, merged.ToString(), cancellation);
        }

        return Completed("Done.");
    }

    private async Task<EngineOutcome> Carry(CancellationToken cancellation)
    {
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, interruption.Token);

        try
        {
            while (true)
            {
                linked.Token.ThrowIfCancellationRequested();
                string? directive;
                await gate.WaitAsync(cancellation);

                try
                {
                    directive = state.Pending.FirstOrDefault();

                    // Nothing is left, so nothing can join any more.
                    isEnded = directive is null;
                }
                finally
                {
                    gate.Release();
                }

                if (directive is null)
                {
                    break;
                }

                if (isPausing)
                {
                    return new EngineOutcome { Kind = EngineOutcomeKind.Paused };
                }

                string[] parts = directive.Split(' ', 2);
                string rest = parts.Length > 1 ? parts[1] : "";

                switch (parts[0])
                {
                    case "fail":
                        await Consume(cancellation);
                        return new EngineOutcome { Kind = EngineOutcomeKind.Failed, Text = rest };
                    case "limit":
                        await Consume(cancellation);
                        return new EngineOutcome { Kind = EngineOutcomeKind.LimitReached, ResetsAt = DateTimeOffset.UtcNow.AddSeconds(double.TryParse(rest, CultureInfo.InvariantCulture, out double seconds) ? seconds : 60) };
                    default:
                        await Carry(parts[0], rest, linked.Token);
                        await Consume(cancellation);
                        break;
                }
            }
        }
        catch (OperationCanceledException) when (interruption.IsCancellationRequested && !cancellation.IsCancellationRequested)
        {
            return new EngineOutcome { Kind = EngineOutcomeKind.Paused };
        }

        string summary = state.Said.Count > 0 ? string.Join('\n', state.Said) : "Done.";
        return Completed(state.Compatibility is null ? summary : $"{summary}\nCOMPATIBILITY: {state.Compatibility}");
    }

    private async Task Carry(string word, string rest, CancellationToken cancellation)
    {
        switch (word)
        {
            case "write":
            case "append":
                string[] parts = rest.Split(' ', 2);
                string file = Within(parts[0]);
                string content = parts.Length > 1 ? parts[1].Replace("\\n", "\n", StringComparison.Ordinal) : "";
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);

                if (word == "write")
                {
                    await File.WriteAllTextAsync(file, content, cancellation);
                }
                else
                {
                    await File.AppendAllTextAsync(file, content, cancellation);
                }

                break;
            case "delete":
                File.Delete(Within(rest));
                break;
            case "run":
                await Command(rest, cancellation);
                break;
            case "status":
                sink.Status(rest);
                break;
            case "say":
                state.Said.Add(rest);
                break;
            case "sleep":
                await Task.Delay(TimeSpan.FromSeconds(double.Parse(rest, CultureInfo.InvariantCulture)), cancellation);
                break;
            case "compat":
                state.Compatibility = rest;
                break;
            case "tokens":
                sink.Usage(long.Parse(rest, CultureInfo.InvariantCulture), []);
                break;
        }
    }

    private string Within(string relative)
    {
        string full = Path.GetFullPath(relative, Folder());
        return full.StartsWith(Path.GetFullPath(task.Environment!.Folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? full : throw new WorkerException($"'{relative}' is outside the copy.");
    }

    private async Task Command(string command, CancellationToken cancellation)
    {
        using Process process = task.Environment!.Start(Folder(), command);
        process.StandardInput.Close();
        Task output = process.StandardOutput.ReadToEndAsync(cancellation);
        Task errors = process.StandardError.ReadToEndAsync(cancellation);

        try
        {
            await process.WaitForExitAsync(cancellation);
            await Task.WhenAll(output, errors);
        }
        catch (OperationCanceledException)
        {
            process.Kill(true);
            throw;
        }
    }

    private async Task Consume(CancellationToken cancellation)
    {
        await gate.WaitAsync(cancellation);

        try
        {
            state.Pending.RemoveAt(0);
            await Save(cancellation);
        }
        finally
        {
            gate.Release();
        }
    }
}
