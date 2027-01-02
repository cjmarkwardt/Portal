namespace Markwardt.Portal.Dev;

/// <summary>Deletes what belongs to a deleted account and, when asked, what it wrote.</summary>
internal interface IAccountRemoval
{
    /// <summary>Deletes it, noting it so that a restore deletes it again.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="withContent">Whether what the account wrote goes too.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    /// <exception cref="DevException">Something could not be reached, so it has to be done again.</exception>
    Task Delete(string userId, bool withContent, CancellationToken cancellation = default);

    /// <summary>Deletes again what every deleted account had, as after something was restored.</summary>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Reapply(CancellationToken cancellation = default);

    /// <summary>Keeps the list of deleted accounts beside the suite backups too.</summary>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Note(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="portal">The portal, for its Spaces.</param>
/// <param name="store">The state.</param>
/// <param name="people">The users.</param>
/// <param name="removals">Removes engines and agents.</param>
/// <param name="runners">The runners.</param>
/// <param name="machine">The change states.</param>
/// <param name="jobs">The jobs.</param>
/// <param name="desk">The Help conversations.</param>
/// <param name="dependencies">What changes wait on.</param>
/// <param name="voices">How accounts are marked in what the AI says.</param>
/// <param name="maintenance">Says when nothing is written.</param>
/// <param name="tokens">The access tokens of git.</param>
/// <param name="notifier">Takes back what was told of deleted changes.</param>
/// <param name="chats">The side chats.</param>
/// <param name="journals">The journals.</param>
/// <param name="cycles">The missions.</param>
/// <param name="logger">The log.</param>
internal sealed class AccountRemoval([FromKeyedServices(DevModule.Key)] IPortal portal, IStore store, IPeople people, IRemovals removals, IRunnerService runners, IChangeMachine machine, IJobs jobs, IHelpDesk desk, IDependencies dependencies, IVoices voices, IMaintenance maintenance, IGitTokens tokens, INotifier notifier, ISideChats chats, IJournals journals, ICycles cycles, ILogger<AccountRemoval> logger) : IAccountRemoval
{
    private readonly SemaphoreSlim writing = new(1, 1);
    private readonly string file = "deleted-accounts.json";

    /// <inheritdoc />
    public async Task Delete(string userId, bool withContent, CancellationToken cancellation = default)
    {
        if (maintenance.IsOn)
        {
            throw new DevException("The portal is in maintenance.", 503);
        }

        await people.Refresh(cancellation: cancellation);
        await store.Run(() => Record(userId, withContent), cancellation);
        bool isWhole = await Apply(userId, withContent, cancellation);
        await Note(cancellation);
        if (!isWhole)
        {
            throw new DevException("Some suites cannot be reached, so it is finished later.", 503);
        }
    }

    /// <inheritdoc />
    public async Task Reapply(CancellationToken cancellation = default)
    {
        if (maintenance.IsOn)
        {
            return;
        }

        List<DeletedAccountData> noted = await Read(cancellation);
        List<DeletedAccountData> all = await store.Run(
            () =>
            {
                noted.ForEach(account => Record(account.Id, account.WithContent));
                return store.Global.DeletedAccounts.ToList();
            },
            cancellation);
        foreach (DeletedAccountData account in all)
        {
            await Apply(account.Id, account.WithContent, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Note(CancellationToken cancellation = default)
    {
        await writing.WaitAsync(cancellation);
        try
        {
            if (await portal.Spaces.Folder(DataGroups.Backups, cancellation: cancellation) is not { } folder)
            {
                return;
            }

            List<DeletedAccountData> noted = await Read(cancellation);
            List<DeletedAccountData> all = [.. (await store.Run(() => store.Global.DeletedAccounts.ToList(), cancellation)).Concat(noted)
                .GroupBy(account => account.Id)
                .Select(group => new DeletedAccountData { Id = group.Key, WithContent = group.Any(account => account.WithContent) })
                .OrderBy(account => account.Id, StringComparer.Ordinal)];
            if (all.Count == 0)
            {
                return;
            }

            string target = Path.Combine(folder, file);
            await File.WriteAllTextAsync(target + ".partial", JsonSerializer.Serialize(all), cancellation);
            File.Move(target + ".partial", target, true);
        }
        catch (Exception exception) when (exception is PortalSpaceException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "The list of deleted accounts could not be kept beside the backups.");
        }
        finally
        {
            writing.Release();
        }
    }

    private async Task<List<DeletedAccountData>> Read(CancellationToken cancellation = default)
    {
        try
        {
            string? folder = await portal.Spaces.Folder(DataGroups.Backups, cancellation: cancellation);
            return folder is not null && File.Exists(Path.Combine(folder, file))
                ? JsonSerializer.Deserialize<List<DeletedAccountData>>(await File.ReadAllTextAsync(Path.Combine(folder, file), cancellation)) ?? []
                : [];
        }
        catch (Exception exception) when (exception is PortalSpaceException or IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(exception, "The list of deleted accounts beside the backups could not be read.");
            return [];
        }
    }

    private void Record(string userId, bool withContent)
    {
        if (store.Global.DeletedAccounts.Find(userId) is { } known)
        {
            if (!withContent || known.WithContent)
            {
                return;
            }

            store.Global.DeletedAccounts.Remove(userId);
        }

        store.Global.DeletedAccounts.Add(new() { Id = userId, WithContent = withContent });
    }

    // Whether every suite could be gone through.
    private Task<bool> Apply(string userId, bool withContent, CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                Own(userId);
                foreach (SuiteState suite in store.Suites.ToList())
                {
                    Membership(suite, userId);
                    if (withContent)
                    {
                        Content(suite, userId);
                    }
                }

                return store.Global.Suites.All(entry => entry.IsOld || store.Suite(entry.Id) is not null);
            },
            cancellation);

    // What is kept for all of Dev and belongs to the account alone.
    private void Own(string userId)
    {
        foreach (EngineData engine in store.Global.Engines.Where(engine => engine.OwnerId == userId).ToList())
        {
            removals.Delete(engine);
        }

        foreach (ImageEngineData engine in store.Global.ImageEngines.Where(engine => engine.OwnerId == userId).ToList())
        {
            removals.Delete(engine);
        }

        foreach (AgentData agent in store.Global.Agents.Where(agent => agent.OwnerId == userId).ToList())
        {
            removals.Delete(agent);
        }

        foreach (RunnerData runner in store.Global.Runners.Where(runner => runner.UserId == userId).ToList())
        {
            if (!runner.IsRemoved)
            {
                runners.Remove(runner.Id);
            }

            // Its token stays until the runner is told; whose computer it was does not.
            runner.UserId = "";
            runner.MachineId = "";
            runner.Name = "";
        }

        foreach (RunnerNameData name in store.Global.RunnerNames.Where(name => name.Id.StartsWith($"{userId}/", StringComparison.Ordinal)).ToList())
        {
            store.Global.RunnerNames.Remove(name.Id);
        }

        foreach (UploadData upload in store.Global.Uploads.Where(item => item.UserId == userId).ToList())
        {
            store.Global.Uploads.Remove(upload.Id);
        }

        tokens.Forget(userId);
        store.Global.Accounts.Remove(userId);
    }

    private void Membership(SuiteState suite, string userId)
    {
        SuiteData data = suite.Data;
        if (suite.Help.Find(userId) is not null)
        {
            desk.Stop(suite.Id, userId);
            suite.Help.Remove(userId);
        }

        chats.DeletePrivate(suite, userId);
        data.Members.Remove(userId);
        data.TrackerIds.Remove(userId);
        data.Banned.Remove(userId);
        data.UsedAddresses.Remove(userId);
        data.Posts.RemoveAll(post => post.UserId == userId);
        foreach (InviteData invite in data.Invites.Where(invite => invite.MakerId == userId).ToList())
        {
            data.Invites.Remove(invite);
            string id = invite.Id;
            store.Defer(token => portal.Invites.Revoke(id, token));
        }

        foreach (ChangeData change in suite.Changes)
        {
            change.FollowedByIds.Remove(userId);
            change.Seen.Remove(userId);

            // Nobody else ever saw these.
            change.Prepared.RemoveAll(prompt => prompt.IsPrivate && prompt.Owner == userId);
        }
    }

    private void Content(SuiteState suite, string userId)
    {
        // Decided on what there is before any of it goes.
        List<ChangeData> gone = [.. suite.Changes.Where(change => IsOnlyTheirs(suite, change, userId))];
        HashSet<string> files = [.. suite.Attachments.Where(file => file.UserId == userId).Select(file => file.Id)];
        foreach (ChangeData change in gone)
        {
            Delete(suite, change);
        }

        string mark = voices.Mark(userId);
        foreach (ChangeData change in suite.Changes.ToList())
        {
            Strip(suite, change, userId, mark, files);
        }

        cycles.Strip(suite, userId);
        chats.Strip(suite, userId);
        journals.Strip(suite, userId);

        foreach (ReleaseData release in suite.Releases)
        {
            release.Highlights = Without(release.Highlights, mark);
            release.Said = [.. release.Said.Select(said => Without(said, mark)).Where(said => said.Length > 0)];
        }

        if (files.Count > 0)
        {
            List<string> paths = [];
            foreach (string id in files)
            {
                if (suite.AttachmentRoot is { } folder)
                {
                    paths.Add(Path.Combine(folder, id));
                    suite.Attachments.Remove(id);
                }
            }

            store.Defer(_ =>
            {
                foreach (string path in paths)
                {
                    File.Delete(path);
                }

                return Task.CompletedTask;
            });
        }
    }

    // One they reported, which was not worked on, nobody else wrote in and nothing depends on.
    private bool IsOnlyTheirs(SuiteState suite, ChangeData change, string userId)
        => change.ReporterId == userId
            && (change.ReportWriterId ?? userId) == userId
            && !change.WorkedOn && !change.HasFiles && change.JobId is null
            && change.State is not (ChangeState.Working or ChangeState.Merging or ChangeState.Merged or ChangeState.Released)
            && change.Comments.All(comment => comment.AuthorId == userId)
            && change.Prepared.Concat(change.Queued).All(prompt => prompt.AuthorId == userId)
            && change.Thread.All(entry => entry.Kind != ThreadEntryKind.Prompt || (entry.WriterId ?? entry.AuthorId) == userId)
            && suite.Chats.Peek().All(chat => chat.ChangeId != change.Id || chat.Entries.All(entry => entry.IsAnswer || entry.AuthorId == userId))
            && dependencies.Dependents(suite, change.Id).Count == 0;

    private void Delete(SuiteState suite, ChangeData change)
    {
        machine.Stop(suite, change);
        chats.DeleteAll(suite, change.Id);
        jobs.Forget(suite, change);
        journals.Leave(suite, change);
        cycles.Leave(suite, change);
        suite.Changes.Remove(change.Id);
        notifier.Withdraw($"change:{change.Id}");
    }

    private void Strip(SuiteState suite, ChangeData change, string userId, string mark, HashSet<string> files)
    {
        // Whether a conversation of an engine may hold something of theirs.
        bool isHeld = false;
        bool IsTheirs(PromptData prompt)
            => prompt.AuthorId == userId;
        void Held(int removed)
            => isHeld |= removed > 0;
        void Quotes(List<QuoteData> quotes)
            => Held(quotes.RemoveAll(quote => quote.AuthorId == userId));
        void Files(List<string> attached)
            => Held(attached.RemoveAll(files.Contains));
        void Answers(List<AnswerData> answers)
        {
            Held(answers.RemoveAll(answer => answer.AskerId == userId));
            foreach (AnswerData answer in answers.Where(answer => answer.Answer.Contains(mark, StringComparison.Ordinal)))
            {
                answer.Answer = Without(answer.Answer, mark);
                isHeld = true;
            }
        }

        void Prompt(PromptData prompt)
        {
            Answers(prompt.Answers);
            Quotes(prompt.Quotes);
            Files(prompt.AttachmentIds);
        }

        change.Comments.RemoveAll(comment => comment.AuthorId == userId);
        change.Comments.ForEach(comment => Files(comment.AttachmentIds));
        if ((change.ReportWriterId ?? change.ReporterId) == userId && (change.Report.Length > 0 || change.ReportAttachmentIds.Count > 0))
        {
            change.Report = "";
            change.ReportAttachmentIds = [];
            isHeld = true;
        }

        Files(change.ReportAttachmentIds);
        Held(change.Prepared.RemoveAll(IsTheirs));
        Held(change.Queued.RemoveAll(IsTheirs));
        change.Prepared.ForEach(Prompt);
        change.Queued.ForEach(Prompt);
        if (change.Retry is { } retry)
        {
            if (IsTheirs(retry))
            {
                change.Retry = null;
                isHeld = true;
            }
            else
            {
                Prompt(retry);
            }
        }

        if (change.Loop?.UserId == userId)
        {
            change.Loop = null;
            isHeld = true;
        }

        if (change.CancelledBy == userId)
        {
            change.CancelReason = null;
        }

        Held(change.Thread.RemoveAll(entry => entry.Kind == ThreadEntryKind.Prompt && (entry.WriterId ?? entry.AuthorId) == userId));
        foreach (ThreadData entry in change.Thread.ToList())
        {
            Quotes(entry.Quotes);
            Answers(entry.Answers);
            Files(entry.AttachmentIds);
            if (entry.Kind is ThreadEntryKind.Status or ThreadEntryKind.Summary && entry.Text.Contains(mark, StringComparison.Ordinal))
            {
                entry.Text = Without(entry.Text, mark);
                isHeld = true;
            }
        }

        if (change.History?.Contains(mark, StringComparison.Ordinal) == true)
        {
            change.History = Without(change.History, mark);
            isHeld = true;
        }

        List<JobData> running = [.. suite.Jobs.Where(job => job.ChangeId == change.Id && job.Kind != JobKind.Chat)];
        foreach (JobData job in running)
        {
            Held(job.Asked.RemoveAll(IsTheirs) + job.Joined.RemoveAll(IsTheirs));
            job.Asked.ForEach(Prompt);
            job.Joined.ForEach(Prompt);
            Files(job.AttachmentIds);
        }

        if (!isHeld)
        {
            return;
        }

        // Its engines' conversations are dropped, and the next turn is briefed from what is left.
        change.Sessions.Clear();
        jobs.ForgetConversations(suite, change);
        foreach (JobData job in running)
        {
            foreach (ControlData control in store.Global.Controls.Where(control => control.Job is { Kind: RunnerJobKind.Send } sent && sent.TargetJobId == job.Id).ToList())
            {
                store.Global.Controls.Remove(control.Id);
            }

            if (suite.Jobs.Find(job.Id) is not null)
            {
                // Taken back as work that goes on, without counting on the conversation that is dropped.
                change.CheckpointBehind = change.CheckpointBehind || job.IsStarted;
                job.Continue = job.Continue || job.IsStarted;
                job.IsStarted = false;
                machine.CutOff(suite, job, "A deleted account's words were in its conversation.");
            }
        }
    }

    // Takes out the lines that name the account.
    private string Without(string text, string mark)
        => text.Contains(mark, StringComparison.Ordinal)
            ? string.Join('\n', text.ReplaceLineEndings("\n").Split('\n').Where(line => !line.Contains(mark, StringComparison.Ordinal)))
            : text;
}
