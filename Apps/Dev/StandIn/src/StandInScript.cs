namespace Markwardt.Portal.Dev.StandIn;

/// <summary>
/// An AI for tests over Live AI's fake: every line of a prompt that begins with a known word is carried out. Its
/// conversations outlive the worker it is given to, for as long as it does itself.
/// </summary>
internal sealed class StandInScript
{
    private readonly string[] directives = ["write", "append", "delete", "run", "status", "say", "sleep", "fail", "limit", "compat", "tokens", "journal", "image", "edit", "hand", "refused"];

    private readonly string resuming = "Continue the work ";

    private readonly TimeSpan tick = TimeSpan.FromMilliseconds(50);

    private readonly Lock gate = new();

    private readonly Dictionary<string, FakePrompter> prompters = [];

    private readonly Dictionary<string, StandInConversation> conversations = [];

    /// <summary>Opens the fake in place of Live AI.</summary>
    /// <param name="folder">Where Live AI would keep its data.</param>
    /// <param name="environment">What it would run in.</param>
    /// <returns>The prompter for the worker.</returns>
    public IPrompter Open(string folder, PromptEnvironment environment)
    {
        lock (gate)
        {
            if (!prompters.TryGetValue(folder, out FakePrompter? prompter))
            {
                prompter = new(environment)
                {
                    Models = _ => [new() { Id = "stand-in", Name = "stand-in", Latest = new() { ModelId = "stand-in", Efforts = ["low", "high"] } }],
                };
                FakePrompter made = prompter;
                prompter.OnCreate = session => session.ReplyWith(prompt => Answer(made, session.Id, prompt));
                foreach (PromptProvider provider in (PromptProvider[])[PromptProvider.Claude, PromptProvider.Codex, PromptProvider.Copilot, PromptProvider.Local])
                {
                    prompter.Tools.Place(provider, $"/stand-in/{provider}");
                }

                prompters[folder] = prompter;
            }

            // Like the real one, it has a folder from then on.
            Directory.CreateDirectory(folder);
            prompter.Reconfigure(environment);
            return KeptPrompter.Of(prompter, Conversation);
        }
    }

    private StandInConversation Conversation(string id)
    {
        lock (gate)
        {
            return conversations.TryGetValue(id, out StandInConversation? found) ? found : conversations[id] = new();
        }
    }

    private IEnumerable<PromptEvent> Answer(FakePrompter prompter, string id, FakePrompt prompt)
    {
        FakePromptSession session = prompter.Sessions.Single(found => found.Id == id);
        StandInConversation conversation = Conversation(id);
        conversation.IsStopped = false;
        return session.Configuration.IsShellAllowed ? Work(prompter, session, conversation, prompt)
            : prompt.Schema is { } schema ? [Said(Question(schema, prompt.Text))]
            : Chat(session, conversation, prompt);
    }

    // What is asked shows in the shape the answer is to have.
    private object Question(JsonElement schema, string prompt)
    {
        JsonElement properties = schema.GetProperty("properties");
        return properties.TryGetProperty("title", out _) ? new { title = Title(prompt) }
            : properties.TryGetProperty("highlights", out _) ? new { highlights = prompt.Split('\n').Where(line => line.StartsWith("- ", StringComparison.Ordinal)).Select(line => line[2..]) }
            : properties.TryGetProperty("changes", out _) ? new { changes = Picks(prompt) }
            : properties.TryGetProperty("brief", out _) ? new { brief = Told(prompt), picks = "- Older changes" }
            : properties.TryGetProperty("labels", out _) ? new { labels = new[] { new { name = "Chore", color = "#64748b", reason = "The stand-in always suggests this." } } }
            : new { answer = $"The stand-in's answer to: {prompt.Split('\n').Last(line => line.Trim().Length > 0)}" };
    }

    // What asks for the title comes first, then a blank line, then the report.
    private string Title(string prompt)
    {
        string report = prompt.Split("\n\n", 2) is [_, string rest] && rest.Trim().Length > 0 ? rest : prompt;
        string[] lines = report.Split('\n');
        string[] quoted = [.. lines.Where(line => line.StartsWith("> ", StringComparison.Ordinal))];
        string first = (quoted.Length > 0 ? quoted : lines).Select(Unquoted).FirstOrDefault(line => line.Length > 0) ?? "";
        return first.Length > 60 ? first[..60] : first;
    }

    // A mission's planner takes what it was told as it is, both for its notes and for what each change is to do.
    private string Told(string prompt)
        => string.Join('\n', prompt.Split('\n').Where(line => line.StartsWith("> ", StringComparison.Ordinal)).Select(Unquoted));

    private IEnumerable<object> Picks(string prompt)
    {
        string told = Told(prompt);
        int count = Regex.Match(prompt, "Pick the next changes, ([0-9]+) at most") is { Success: true } most ? int.Parse(most.Groups[1].Value, CultureInfo.InvariantCulture) : 1;
        return [.. Enumerable.Range(1, count).Select(number => new { title = $"Stand-in change {number}", prompt = told.Length > 0 ? told : "Do something." })];
    }

    // What people wrote reaches it quoted, under lines that say who did.
    private string Unquoted(string line)
        => line.Trim() is var text && text.StartsWith("> ", StringComparison.Ordinal) ? text[2..].Trim() : text;

    private List<string> Parse(string prompt)
        => [.. prompt.Split('\n').Select(Unquoted).Where(line => directives.Contains(line.Split(' ')[0]))];

    private PromptMessageEvent Said(object answer)
        => new() { Text = answer as string ?? JsonSerializer.Serialize(answer, DevJson.Options) };

    private PromptMessageEvent Ended(string end, string text, string? line = null)
        => Said(new WorkAnswer { End = end, Summary = end == WorkAnswer.Done ? text : "", Reason = end == WorkAnswer.Done ? null : text, Line = line });

    private PromptToolCallEvent Tool(string word)
        => new() { Id = Guid.NewGuid().ToString("N"), Name = word };

    private PromptException Failure(string message)
        => new(new PromptFailure { Kind = PromptFailureKind.Unknown, Message = message });

    private PromptException Limit(string seconds)
        => new(new PromptFailure
        {
            Kind = PromptFailureKind.UsageLimit,
            Message = "The stand-in is at its limit.",
            ResetsAt = double.TryParse(seconds, CultureInfo.InvariantCulture, out double after) ? DateTimeOffset.UtcNow.AddSeconds(after) : null,
        });

    private IEnumerable<PromptEvent> Wait(StandInConversation conversation, Func<bool> isOver)
    {
        while (!conversation.IsStopped && !isOver())
        {
            yield return new PromptDeltaEvent { Text = "" };
            Thread.Sleep(tick);
        }
    }

    private IEnumerable<PromptEvent> Sleep(StandInConversation conversation, string seconds)
    {
        DateTimeOffset until = DateTimeOffset.UtcNow.AddSeconds(double.Parse(seconds, CultureInfo.InvariantCulture));
        return Wait(conversation, () => DateTimeOffset.UtcNow >= until);
    }

    // The product's folder is named in front of the files that say how to work on it.
    private string Product(FakePromptSession session)
        => Path.Combine(session.WorkspacePath, Regex.Match(session.Configuration.Instructions ?? "", "`([^`/]+)/AGENTS.md`").Groups[1].Value);

    private string Within(FakePromptSession session, string relative)
    {
        string full = Path.GetFullPath(relative, Product(session));
        return full.StartsWith(session.WorkspacePath + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? full : throw Failure($"'{relative}' is outside the copy.");
    }

    private IEnumerable<PromptEvent> Chat(FakePromptSession session, StandInConversation conversation, FakePrompt prompt)
    {
        conversation.Prompts.Add(prompt.Text);
        List<string> said = [];
        foreach (string[] words in prompt.Text.Split('\n').Where(line => line.StartsWith("> ", StringComparison.Ordinal)).Select(line => Unquoted(line).Split(' ', 2)))
        {
            string rest = words.ElementAtOrDefault(1) ?? "";
            switch (words[0])
            {
                case "read":
                    string file = Within(session, rest);
                    said.Add(File.Exists(file) ? File.ReadAllText(file).Trim() : $"There is no {rest}.");
                    break;
                case "write":
                    said.Add(IsWritable(Within(session, rest)) ? "Written." : "Refused.");
                    break;
                case "sleep":
                    foreach (PromptEvent waiting in Sleep(conversation, rest))
                    {
                        yield return waiting;
                    }

                    break;
                case "journal":
                    said.Add(Journal(session, rest));
                    break;
                case "hand" or "refused":
                    foreach (PromptEvent helping in Hand(session, rest, words[0] == "refused", said))
                    {
                        yield return helping;
                    }

                    break;
                case "fail":
                    throw Failure(rest);
                case "limit":
                    throw Limit("");
            }
        }

        if (conversation.IsStopped)
        {
            yield break;
        }

        yield return Said(said.Count > 0 ? string.Join('\n', said) : $"The stand-in's answer, {conversation.Prompts.Count} in this conversation.");
    }

    private bool IsWritable(string file)
    {
        try
        {
            File.WriteAllText(file, "");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private IEnumerable<PromptEvent> Work(FakePrompter prompter, FakePromptSession session, StandInConversation conversation, FakePrompt prompt)
    {
        yield return new PromptThinkingEvent { Text = "Working" };

        // Merges, updates and fixes are work like any other, so only what is asked tells them apart.
        if (prompt.Text.Contains("This change is being merged into its line.", StringComparison.Ordinal) || prompt.Text.Contains("This change is being brought up to date:", StringComparison.Ordinal))
        {
            yield return Merge(prompter, session, prompt.Text);
            yield break;
        }

        if (prompt.Text.StartsWith("Before version ", StringComparison.Ordinal))
        {
            string fix = Path.Combine(Product(session), ".standin-fix");
            if (!File.Exists(fix))
            {
                yield return Ended(WorkAnswer.Cannot, "The stand-in cannot fix this.");
                yield break;
            }

            Begin(conversation, File.ReadAllText(fix));
            File.Delete(fix);
        }
        else if (prompt.Text.StartsWith(resuming, StringComparison.Ordinal))
        {
            conversation.Pending.AddRange(Parse(prompt.Text));
        }
        else
        {
            conversation.Prompts.Add(prompt.Text);
            Begin(conversation, prompt.Text);
        }

        int joined = 0;
        bool isPausing = false;
        while (true)
        {
            foreach (string text in prompt.Steered.Skip(joined).ToList())
            {
                joined++;
                if (text.StartsWith("Pause now", StringComparison.Ordinal))
                {
                    isPausing = true;
                    continue;
                }

                conversation.Prompts.Add(text);
                conversation.Pending.AddRange(Parse(text));
            }

            if (conversation.Pending.Count == 0)
            {
                break;
            }

            if (isPausing)
            {
                yield return Ended(WorkAnswer.Unfinished, "Paused.");
                yield break;
            }

            string[] parts = conversation.Pending[0].Split(' ', 2);
            string rest = parts.Length > 1 ? parts[1] : "";
            if (parts[0] is "fail" or "limit")
            {
                conversation.Pending.RemoveAt(0);
                throw parts[0] == "fail" ? Failure(rest) : Limit(rest.Length > 0 ? rest : "60");
            }

            foreach (PromptEvent done in Carry(prompter, session, conversation, parts[0], rest))
            {
                yield return done;
            }

            // What it was at is done again when the work is taken up.
            if (conversation.IsStopped)
            {
                yield break;
            }

            conversation.Pending.RemoveAt(0);
        }

        yield return Ended(WorkAnswer.Done, conversation.Said.Count > 0 ? string.Join('\n', conversation.Said) : "Done.", conversation.Line);
    }

    // A new prompt replaces whatever was left of an earlier one.
    private void Begin(StandInConversation conversation, string prompt)
    {
        conversation.Pending.Clear();
        conversation.Said.Clear();
        conversation.Line = null;
        conversation.Pending.AddRange(Parse(prompt));
    }

    private IEnumerable<PromptEvent> Carry(FakePrompter prompter, FakePromptSession session, StandInConversation conversation, string word, string rest)
    {
        switch (word)
        {
            case "write" or "append":
                yield return Tool(word);
                string[] parts = rest.Split(' ', 2);
                string file = Within(session, parts[0]);
                string content = parts.Length > 1 ? parts[1].Replace("\\n", "\n", StringComparison.Ordinal) : "";
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                if (word == "write")
                {
                    File.WriteAllText(file, content);
                }
                else
                {
                    File.AppendAllText(file, content);
                }

                break;
            case "delete":
                yield return Tool(word);
                File.Delete(Within(session, rest));
                break;
            case "run":
                yield return Tool(word);
                foreach (PromptEvent running in Command(prompter, session, conversation, rest))
                {
                    yield return running;
                }

                break;
            case "status":
                // It counts as a status once more follows it.
                yield return Said(rest);
                yield return Tool(word);
                break;
            case "say":
                conversation.Said.Add(rest);
                break;
            case "sleep":
                yield return Tool(word);
                foreach (PromptEvent waiting in Sleep(conversation, rest))
                {
                    yield return waiting;
                }

                break;
            case "journal":
                conversation.Said.Add(Journal(session, rest));
                break;
            case "image" or "edit":
                yield return Tool("generate_image");
                conversation.Said.Add(Image(session, word == "edit", rest));
                break;
            case "hand" or "refused":
                foreach (PromptEvent helping in Hand(session, rest, word == "refused", conversation.Said))
                {
                    yield return helping;
                }

                break;
            case "compat":
                conversation.Line = rest;
                break;
            case "tokens":
                yield return new PromptUsageEvent { Usage = new() { OutputTokens = long.Parse(rest, CultureInfo.InvariantCulture) } };
                break;
        }
    }

    // Such as "read line", "write line A note", "open 1a2b3c4d" or "remove 1a2b3c4d".
    private string Journal(FakePromptSession session, string words)
    {
        string[] parts = words.Split(' ', 3);
        string which = parts.ElementAtOrDefault(1) ?? "";
        (string tool, object given) = parts[0] switch
        {
            "read" => ("read_journal", (object)new { journal = which.Length > 0 ? which : null }),
            "write" => ("write_note", new { journal = which, text = parts.ElementAtOrDefault(2) }),
            "open" => ("open_note", new { id = which }),
            _ => ("remove_note", new { id = which }),
        };
        return session.Transient.Tools.Any(found => found.Name == tool)
            ? session.CallTool(tool, JsonSerializer.Serialize(given)).GetAwaiter().GetResult().Text
            : "There are no journals.";
    }

    // Such as "image art/cat.png A cat" or "edit art/cat.png art/hat.png Give it a hat", where the file made comes last. The
    // fake has no tool for images, so this is what Live AI's does: it hands the generator of the session what is asked for.
    private string Image(FakePromptSession session, bool isEdit, string words)
    {
        string[] parts = words.Split(' ', isEdit ? 3 : 2);
        string target = Within(session, parts[isEdit ? 1 : 0]);
        if (session.Transient.ImageGeneration is not CustomImageSetup { Generator: { } generator } || !session.Configuration.IsImageGenerationAllowed || (isEdit && !session.Configuration.IsImageEditingAllowed))
        {
            return "That cannot be done with images.";
        }

        if (File.Exists(target))
        {
            return $"{parts[isEdit ? 1 : 0]} is already there.";
        }

        try
        {
            IReadOnlyList<PromptImageResult> made = generator.Generate(new() { Prompt = parts[^1], Images = isEdit ? [File.ReadAllBytes(Within(session, parts[0]))] : [] }).GetAwaiter().GetResult();
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, made[0].Content.Span);
            return "Saved an image.";
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }
    }

    // Such as "Reviewer 50 Look at it", which hands that to the helper of the name, who uses so many tokens; "-" names none.
    private IEnumerable<PromptEvent> Hand(FakePromptSession session, string words, bool isRefused, List<string> said)
    {
        string[] parts = words.Split(' ', 3);
        string? name = parts[0] == "-" ? null : parts[0];
        string id = Guid.NewGuid().ToString("N");
        yield return new PromptToolCallEvent { Id = id, Server = "liveai", Name = "delegate", Input = JsonSerializer.SerializeToElement(new Dictionary<string, string?> { ["task"] = parts[2], ["helper"] = name }) };

        PromptHelper? helper = session.Configuration.Helpers.FirstOrDefault(found => found.Name == name);
        if (name is null ? session.Configuration.Delegation != PromptDelegation.Open : helper is null)
        {
            said.Add($"There is no helper {parts[0]}.");
            yield return new PromptToolResultEvent { Id = id, Output = "There is no such helper.", IsError = true };
            yield break;
        }

        PromptHelperEvent Told(PromptEvent happened)
            => new() { Id = id, Helper = name, Provider = helper?.Setup switch { CodexSetup => PromptProvider.Codex, CopilotSetup => PromptProvider.Copilot, LocalSetup => PromptProvider.Local, _ => PromptProvider.Claude }, Happened = happened };

        yield return Told(new PromptUsageEvent { Usage = new() { OutputTokens = long.Parse(parts[1], CultureInfo.InvariantCulture) } });
        if (isRefused)
        {
            PromptException limit = Limit("3600");
            yield return Told(new PromptFailureEvent { Failure = limit.Failure, Exception = limit });
        }

        said.Add($"{parts[0]} {(isRefused ? "was refused" : "helped")}.");
        yield return new PromptToolResultEvent { Id = id, Output = isRefused ? "The helper is at its limit." : "Helped.", IsError = isRefused };
    }

    private IEnumerable<PromptEvent> Command(FakePrompter prompter, FakePromptSession session, StandInConversation conversation, string command)
    {
        using System.Diagnostics.Process process = prompter.Environment.ToolProcesses!.Start(new() { WorkspaceFolder = session.WorkspacePath, WorkingFolder = Product(session), Command = command });
        bool isOver = false;
        try
        {
            process.StandardInput.Close();
            Task output = Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
            foreach (PromptEvent waiting in Wait(conversation, () => process.HasExited && output.IsCompleted))
            {
                yield return waiting;
            }

            isOver = !conversation.IsStopped;
        }
        finally
        {
            if (!isOver)
            {
                process.Kill(true);
            }
        }
    }

    // A merge has a conversation of its own, apart from the change's, which is what is judged.
    private PromptMessageEvent Merge(FakePrompter prompter, FakePromptSession session, string prompt)
    {
        string change = session.Configuration.Labels.GetValueOrDefault("change") ?? "";
        change = change.EndsWith("-merge", StringComparison.Ordinal) ? change[..^"-merge".Length] : change;
        string[] asked =
        [
            .. prompter.Sessions
                .Where(found => found.Configuration.Labels.GetValueOrDefault("change") == change)
                .SelectMany(found => Conversation(found.Id).Prompts)
                .SelectMany(text => text.Split('\n'))
                .Select(Unquoted),
        ];
        if (asked.Contains("unresolvable"))
        {
            return Ended(WorkAnswer.Cannot, "The conflict cannot be resolved.");
        }

        // Instructions for merging such as "reject secret" turn away a change whose conversation has that line.
        string[] banned = [.. (session.Configuration.Instructions ?? "").Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith("reject ", StringComparison.Ordinal)).Select(line => line["reject ".Length..])];
        if (asked.FirstOrDefault(line => banned.Any(word => line.Contains(word, StringComparison.Ordinal))) is { } found)
        {
            return Ended(WorkAnswer.Rejected, $"It has the line \"{found}\".");
        }

        foreach (string file in Conflicts(prompt).Select(conflict => Path.Combine(Product(session), conflict)).Where(File.Exists))
        {
            Resolve(file);
        }

        return Ended(WorkAnswer.Done, "Done.");
    }

    // The conflicted files are named at the end of the line that says they have markers.
    private IReadOnlyList<string> Conflicts(string prompt)
        => prompt.Split('\n').FirstOrDefault(line => line.StartsWith("Both sides altered these files", StringComparison.Ordinal)) is { } line
            ? line[(line.LastIndexOf(": ", StringComparison.Ordinal) + 2)..].Trim().Split(", ")
            : [];

    // Keeps both sides.
    private void Resolve(string file)
    {
        StringBuilder merged = new();
        bool isInside = false;
        foreach (string line in Regex.Split(File.ReadAllText(file), "(?<=\n)"))
        {
            if (line.StartsWith("<<<<<<< ", StringComparison.Ordinal))
            {
                isInside = true;
            }
            else if (isInside && line.StartsWith(">>>>>>> ", StringComparison.Ordinal))
            {
                isInside = false;
            }
            else if (!isInside || line.TrimEnd() != "=======")
            {
                merged.Append(line);
            }
        }

        File.WriteAllText(file, merged.ToString());
    }
}
