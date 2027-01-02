namespace Markwardt.Portal.Dev;

/// <summary>
/// Questions to the AI about a change or a line that alter no file; only within <see cref="IStore.Run{T}" />. They are
/// answered from the latest files Dev has, wait for no work and take no session. A mission's planner is such a chat too.
/// </summary>
internal interface ISideChats
{
    /// <summary>Whether a question of a chat is being answered, or waits for a paused agent.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="chat">The chat.</param>
    /// <returns>Whether so.</returns>
    bool IsAnswering(SuiteState suite, ChatData chat);

    /// <summary>
    /// Has the questions at the end of a chat answered, where someone may have its agent do it. They wait while that is
    /// paused.
    /// </summary>
    /// <param name="about">What it is about.</param>
    /// <param name="chat">The chat.</param>
    /// <param name="userId">Who asks.</param>
    void Ask(ChatSubject about, ChatData chat, string userId);

    /// <summary>Has the questions at the end of a chat answered by what was chosen for it.</summary>
    /// <param name="about">What it is about.</param>
    /// <param name="chat">The chat.</param>
    /// <param name="userId">Who asks, or empty for nobody in particular.</param>
    /// <param name="choice">What answers.</param>
    /// <param name="known">What the AI is told along with them, or null for nothing.</param>
    void Ask(ChatSubject about, ChatData chat, string userId, Assignment choice, string? known = null);

    /// <summary>Takes back the question a job answers since its agent was paused, to be answered later.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job.</param>
    void Postpone(SuiteState suite, JobData job);

    /// <summary>Has the question of a chat that waits answered, once something can.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="chat">The chat.</param>
    void Proceed(SuiteState suite, ChatData chat);

    /// <summary>An answer of a side chat with what was asked, to attach to a prompt.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">Who attaches it, to whom a private chat of another is as if it were not there.</param>
    /// <param name="id">The answer.</param>
    /// <param name="isOf">Says of which chats it may be.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="DevException">There is none.</exception>
    AnswerData Answer(SuiteState suite, string userId, string id, Func<ChatData, bool> isOf);

    /// <summary>Gives up the question being answered, if there is one.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="chat">The chat.</param>
    /// <param name="why">What is said of it.</param>
    void Stop(SuiteState suite, ChatData chat, string why);

    /// <summary>Takes in how a question ended.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="job">The job that answered.</param>
    /// <param name="answer">The answer, or null for none.</param>
    /// <param name="problem">Why there is none.</param>
    void Ended(SuiteState suite, JobData job, string? answer, string? problem);

    /// <summary>Deletes a chat, and has the runners that answered in it drop what they keep.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="chat">The chat.</param>
    void Delete(SuiteState suite, ChatData chat);

    /// <summary>Deletes the chats of a change.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="changeId">The change.</param>
    void DeleteAll(SuiteState suite, string changeId);

    /// <summary>Deletes the chats about lines of a product.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="productId">The product.</param>
    void DeleteLines(SuiteState suite, string productId);

    /// <summary>Deletes what nobody but someone saw: their private chats.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">Who.</param>
    void DeletePrivate(SuiteState suite, string userId);

    /// <summary>Takes out of the chats what someone asked, with the answers to it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">Who.</param>
    void Strip(SuiteState suite, string userId);
}

/// <inheritdoc />
/// <param name="agents">The agents.</param>
/// <param name="access">The permissions.</param>
/// <param name="people">The users.</param>
/// <param name="jobs">Hands questions to runners.</param>
/// <param name="briefs">What the AI is given.</param>
/// <param name="voices">Says who wrote what.</param>
/// <param name="time">The clock.</param>
internal sealed class SideChats(IAgents agents, IAccess access, IPeople people, IJobs jobs, IBriefs briefs, IVoices voices, TimeProvider time) : ISideChats
{
    private readonly int mostRecalled = 40_000;

    /// <inheritdoc />
    public bool IsAnswering(SuiteState suite, ChatData chat)
        => chat.DueFor is not null || suite.Jobs.Find(chat.JobId) is not null;

    /// <inheritdoc />
    public void Ask(ChatSubject about, ChatData chat, string userId)
    {
        AgentUse use = new() { UserId = userId, Product = about.Product, Line = about.Line, IsAside = true };
        (Assignment? choice, IReadOnlyList<string> agentIds) = Choose(about, chat, use);
        if (choice is not null)
        {
            Ask(about, chat, userId, choice);
        }
        else if (chat.DueFor is not null || agentIds.Any(agentId => agents.IsPaused(about.Suite, agentId, use)))
        {
            chat.DueFor = userId;
            chat.Problem = null;
        }
        else
        {
            throw new DevException(agents.Why(about.Suite, agentIds[0], use));
        }
    }

    /// <inheritdoc />
    public void Ask(ChatSubject about, ChatData chat, string userId, Assignment choice, string? known = null)
    {
        SuiteState suite = about.Suite;
        int asked = chat.Entries.FindLastIndex(entry => entry.IsAnswer) + 1;
        JobData job = jobs.Create(JobKind.Chat, choice);
        job.ChangeId = about.Change?.Id ?? "";
        job.LineId = about.Change is null ? about.Line.Id : null;
        job.CycleId = about.Cycle?.Id;
        job.ChatId = chat.Id;
        job.UserId = userId;
        job.Instructions = briefs.Questions(about);
        job.Prompt = string.Join("\n\n", chat.Entries.Skip(asked).Select(voices.Turn).Prepend(known).OfType<string>());
        job.Record = about.Change is { } recorded ? briefs.Record(recorded) : null;

        // For an engine without a conversation of the chat, all that came before; for one with, only what it missed.
        List<ChatEntryData> earlier = [.. chat.Entries.Take(asked)];
        job.History = $"{(about.Change is { } change ? briefs.Digest(change) : "")}\n{Recalled(earlier)}".Trim();
        if (chat.Sessions.TryGetValue(choice.Leaf.Engine.Id, out string? seen) && earlier.FindIndex(entry => entry.Id == seen) is >= 0 and int at && at < earlier.Count - 1)
        {
            job.Missed = Recalled([.. earlier.Skip(at + 1)]);
        }

        chat.JobId = job.Id;
        chat.DueFor = null;
        chat.Problem = null;
        chat.RunnerIds.Add(job.ComputerId!);
        jobs.Submit(suite, job);
    }

    /// <inheritdoc />
    public void Postpone(SuiteState suite, JobData job)
    {
        jobs.Cancel(suite, job);
        if (suite.Chats.Find(job.ChatId) is { } chat && chat.JobId == job.Id)
        {
            chat.JobId = null;
            chat.DueFor = job.UserId;
        }
    }

    /// <inheritdoc />
    public void Proceed(SuiteState suite, ChatData chat)
    {
        ChangeData? change = suite.Changes.Find(chat.ChangeId);
        if (chat.DueFor is not { } userId || suite.Lines.Find(change is null ? chat.LineId : change.LineId) is not { State: not LifeState.Retired } line
            || suite.Products.Find(line.ProductId) is not { State: LifeState.Active } product)
        {
            return;
        }

        try
        {
            if (people.Find(userId) is null || !access.Actual(() => access.Has(suite.Data, userId, PermissionKeys.RunAi, product)))
            {
                throw new DevException("Whoever asked may no longer run it.");
            }

            Ask(new() { Suite = suite, Product = product, Line = change is null ? line : briefs.LineOf(suite, change), Change = change }, chat, userId);
        }
        catch (DevException exception)
        {
            chat.DueFor = null;
            chat.Problem = exception.Message;
        }
    }

    /// <inheritdoc />
    public AnswerData Answer(SuiteState suite, string userId, string id, Func<ChatData, bool> isOf)
    {
        foreach (ChatData chat in suite.Chats.Peek().Where(chat => chat.IsSeenBy(userId) && isOf(chat)))
        {
            int at = chat.Entries.FindIndex(entry => entry.Id == id && entry.IsAnswer);
            if (at < 0)
            {
                continue;
            }

            // One that went unanswered was asked along with the next.
            List<ChatEntryData> asked = [.. chat.Entries.Take(at).Reverse().TakeWhile(entry => !entry.IsAnswer).Reverse()];
            return new()
            {
                Id = id,
                AskerId = asked.LastOrDefault()?.AuthorId ?? "",
                AskerRole = asked.LastOrDefault()?.AuthorRole ?? Role.None,
                Question = string.Join("\n\n", asked.Select(entry => entry.Text)),
                Answer = chat.Entries[at].Text,
                FilesTime = chat.Entries[at].FilesTime ?? chat.Entries[at].Time,
            };
        }

        throw DevException.Missing("The answer");
    }

    /// <inheritdoc />
    public void Stop(SuiteState suite, ChatData chat, string why)
    {
        if (suite.Jobs.Find(chat.JobId) is { } job)
        {
            jobs.Cancel(suite, job);
            chat.Problem = why;
        }
        else if (chat.DueFor is not null)
        {
            chat.Problem = why;
        }

        chat.JobId = null;
        chat.DueFor = null;
    }

    /// <inheritdoc />
    public void Ended(SuiteState suite, JobData job, string? answer, string? problem)
    {
        suite.Jobs.Remove(job.Id);
        if (suite.Chats.Find(job.ChatId) is not { } chat || chat.JobId != job.Id)
        {
            return;
        }

        chat.JobId = null;
        if (answer is null || answer.Trim().Length == 0)
        {
            chat.Problem = problem ?? "The AI did not answer.";
            return;
        }

        ChatEntryData entry = new() { Id = Ids.New(), IsAnswer = true, Text = answer, Time = time.GetUtcNow(), FilesTime = job.FilesTime ?? job.Created, AgentName = job.AgentName };
        chat.Entries.Add(entry);
        chat.Sessions[job.EngineId!] = entry.Id;
    }

    /// <inheritdoc />
    public void Delete(SuiteState suite, ChatData chat)
    {
        Stop(suite, chat, "");
        jobs.Forget(suite, chat);
        suite.Chats.Remove(chat.Id);
    }

    /// <inheritdoc />
    public void DeleteAll(SuiteState suite, string changeId)
    {
        foreach (ChatData chat in suite.Chats.Where(chat => chat.ChangeId == changeId).ToList())
        {
            Delete(suite, chat);
        }
    }

    /// <inheritdoc />
    public void DeleteLines(SuiteState suite, string productId)
    {
        foreach (ChatData chat in suite.Chats.Where(chat => chat.LineId is { } lineId && suite.Lines.Find(lineId)?.ProductId == productId).ToList())
        {
            Delete(suite, chat);
        }
    }

    /// <inheritdoc />
    public void DeletePrivate(SuiteState suite, string userId)
    {
        foreach (ChatData chat in suite.Chats.Where(chat => !chat.IsShared && chat.OwnerId == userId).ToList())
        {
            Delete(suite, chat);
        }
    }

    /// <inheritdoc />
    public void Strip(SuiteState suite, string userId)
    {
        string mark = voices.Mark(userId);
        foreach (ChatData chat in suite.Chats.Where(chat => chat.Seen.ContainsKey(userId) || chat.DueFor == userId
            || chat.Entries.Any(entry => entry.AuthorId == userId || entry.Text.Contains(mark, StringComparison.Ordinal) || entry.Quotes.Any(quote => quote.AuthorId == userId))).ToList())
        {
            chat.Seen.Remove(userId);
            List<ChatEntryData> kept = [];
            bool isTheirs = false;
            foreach (ChatEntryData entry in chat.Entries)
            {
                isTheirs = entry.IsAnswer ? isTheirs : entry.AuthorId == userId;
                if (!isTheirs)
                {
                    entry.Quotes.RemoveAll(quote => quote.AuthorId == userId);
                    entry.Text = entry.Text.Replace(mark, "someone", StringComparison.Ordinal);
                    kept.Add(entry);
                }
            }

            if (kept.Count == 0 && chat.CycleId is null)
            {
                Delete(suite, chat);
                continue;
            }

            // The engines' conversations hold what is taken out, and are briefed anew from what is left.
            Stop(suite, chat, "That was not answered.");
            jobs.Forget(suite, chat);
            chat.Entries = kept;
            chat.Sessions.Clear();
            chat.RunnerIds.Clear();
        }
    }

    // The agent picked for the chat, else the default for side chats, else the change's or, on a line, the one of new changes.
    private (Assignment? Choice, IReadOnlyList<string> AgentIds) Choose(ChatSubject about, ChatData chat, AgentUse use)
    {
        (SuiteState suite, ProductData product) = (about.Suite, about.Product);
        IReadOnlyList<IReadOnlyList<string>> usual = chat.AgentId is null ? agents.Set(suite, DefaultUse.SideChats, product) : [];
        if (usual.Count > 0)
        {
            return (agents.Choose(suite, DefaultUse.SideChats, use), [.. usual.SelectMany(group => group)]);
        }

        string agentId = chat.AgentId ?? (about.Change is { } own ? agents.Of(suite, own) : agents.Default(suite, product)) ?? throw new DevException("Choose an agent.");
        if (agents.Find(suite, agentId) is null)
        {
            throw new DevException("Its agent is gone. Choose another.");
        }

        return (about.Change is { } change ? agents.MayPrompt(suite, change, agentId, use.UserId!) : agents.MayPut(suite, use.UserId!, agentId))
            ? (agents.Choose(suite, agentId, use), [agentId])
            : throw DevException.Forbidden($"You may not use {agents.Name(suite, agentId)}.");
    }

    private string Recalled(List<ChatEntryData> entries)
    {
        List<string> turns = [];
        int length = 0;
        foreach (ChatEntryData entry in entries.AsEnumerable().Reverse())
        {
            length += entry.Text.Length;
            if (length > mostRecalled && turns.Count > 0)
            {
                break;
            }

            turns.Insert(0, voices.Turn(entry));
        }

        return string.Join("\n\n", turns);
    }
}
