namespace Markwardt.Portal.Dev;

/// <summary>What a viewer is shown of things; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IViews
{
    /// <summary>A line.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="line">The line.</param>
    /// <returns>The result.</returns>
    LineSummary Line(SuiteState suite, LineData line);

    /// <summary>The lines of a product, newest first.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <returns>The result.</returns>
    IReadOnlyList<LineSummary> Lines(SuiteState suite, string productId);

    /// <summary>A change in a list.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="change">The change.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    ChangeSummary Change(SuiteState suite, ChangeData change, Caller caller);

    /// <summary>The labels of a suite and of some of its products.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="productIds">The products.</param>
    /// <returns>The labels.</returns>
    IReadOnlyList<Label> Labels(SuiteState suite, IReadOnlyList<string> productIds);

    /// <summary>A change's page.</summary>
    /// <param name="item">What the worker reported.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    ChangeView ChangePage(ChangeRef item, Caller caller);

    /// <summary>A release in a list.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <returns>The result.</returns>
    ReleaseSummary Release(SuiteState suite, ReleaseData release);

    /// <summary>A discussion.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="comments">The comments.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    IReadOnlyList<Comment> Comments(SuiteState suite, ProductData product, IReadOnlyList<CommentData> comments, Caller caller);

    /// <summary>Quoted comments.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="quotes">The quotes.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    IReadOnlyList<Quote> Quotes(SuiteState suite, ProductData product, IReadOnlyList<QuoteData> quotes, Caller caller);

    /// <summary>Attached files.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="ids">The ids.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    IReadOnlyList<Attachment> Attachments(SuiteState suite, IEnumerable<string> ids, Caller caller);
}

/// <inheritdoc />
/// <param name="access">The permissions.</param>
/// <param name="people">The users.</param>
/// <param name="briefs">What the AI is given.</param>
/// <param name="agents">The agents.</param>
/// <param name="agentViews">What is shown of agents.</param>
/// <param name="releases">The releases.</param>
/// <param name="time">The clock.</param>
/// <param name="addresses">The readable addresses.</param>
/// <param name="dependencies">What changes wait on.</param>
/// <param name="roles">Who may ban whom.</param>
/// <param name="voices">Names people in what Dev and the AI wrote.</param>
/// <param name="cycles">The missions changes are of.</param>
internal sealed class Views(IAccess access, IPeople people, IBriefs briefs, IAgents agents, IAgentViews agentViews, IReleases releases, TimeProvider time, IAddresses addresses, IDependencies dependencies, IRoleLimits roles, IVoices voices, ICycles cycles) : IViews
{
    private readonly string[] images = [".png", ".jpg", ".jpeg", ".gif", ".webp"];

    /// <inheritdoc />
    public LineSummary Line(SuiteState suite, LineData line)
    {
        ProductData product = suite.Products.Find(line.ProductId)!;
        return new()
        {
            Id = line.Id,
            Address = addresses.Line(suite, line),
            FilesAddress = addresses.Files(suite, line),
            ProductId = line.ProductId,
            Name = product.Kind == ProductKind.Rolling ? product.Name : $"{line.Major}.{line.Minor}",
            Major = line.Major,
            Minor = line.Minor,
            State = line.State,
            LatestVersion = releases.Latest(suite, line.ProductId, line.Id)?.Version,
        };
    }

    /// <inheritdoc />
    public IReadOnlyList<LineSummary> Lines(SuiteState suite, string productId)
        => [.. suite.Lines.Where(line => line.ProductId == productId).OrderByDescending(line => line.Major).ThenByDescending(line => line.Minor).Select(line => Line(suite, line))];

    /// <inheritdoc />
    public ChangeSummary Change(SuiteState suite, ChangeData change, Caller caller)
    {
        ProductData product = suite.Products.Find(change.ProductId)!;
        LineData? line = suite.Lines.Find(change.LineId);
        IReadOnlyList<(DependencyData Dependency, ChangeData On)> unmet = dependencies.Unmet(suite, change);

        // Without sight of the AI work, the state alone is told: not how it goes nor why it waits.
        bool seesWork = access.Has(suite.Data, caller.Id, PermissionKeys.SeeWork, product);
        return new()
        {
            Id = change.Id,
            Number = change.Number,
            Address = addresses.Change(suite, change),
            SuiteId = suite.Id,
            ProductId = product.Id,
            ProductName = product.Name,
            ProductAddress = addresses.Product(suite, product),
            LineAddress = line is null ? null : addresses.Line(suite, line),
            LineId = change.LineId,
            LineName = line is null ? null : product.Kind == ProductKind.Rolling ? product.Name : $"{line.Major}.{line.Minor}",
            Title = change.Title,
            State = change.State,
            Mode = seesWork ? change.Mode : ChangeMode.Act,
            IsPausing = seesWork && suite.Jobs.Find(change.JobId) is { Pausing: true, Restart: false, Kind: not JobKind.Update },
            IsUpdating = seesWork && suite.Jobs.Find(change.JobId) is { Kind: JobKind.Update },
            Behind = !seesWork || change.State is ChangeState.Report or ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled ? 0 : change.Missing.Count,
            WaitsOn = [.. unmet.Select(item => Sees(suite, caller, item.On) ? dependencies.Name(suite, item.On, change) : "a change you cannot see")],
            IsHeld = unmet.Any(item => item.Dependency.Strict),
            AutoResumes = seesWork && change.State == ChangeState.Paused && AutoResumes(change.Pause),
            LabelIds = [.. change.LabelIds],
            Reporter = Reporter(suite, product, change),
            Mission = cycles.Find(suite, change.CycleId) is { } made
                ? new() { Name = made.Cycle.Name, Address = addresses.Cycle(suite, made.Product, made.Cycle), IsActive = cycles.IsActive(suite, made.Product, made.Cycle) }
                : null,
            Updated = change.Updated,
            // Nothing is kept of what those who only read have seen, so nothing is new to them.
            Unread = caller.Id is { } id && access.Has(suite.Data, id, PermissionKeys.Report, product) && (!change.Seen.TryGetValue(id, out DateTimeOffset seen) || seen < change.Updated),
            HasUnreadAnswer = caller.Id is { } asker && suite.Chats.Peek().Any(chat => chat.ChangeId == change.Id && chat.IsUnreadBy(asker)) && access.Has(suite.Data, asker, PermissionKeys.RunAi, product),
            Followed = caller.Id is { } follower && change.FollowedByIds.Contains(follower),
            Comments = change.Comments.Count,
        };
    }

    /// <inheritdoc />
    public IReadOnlyList<Label> Labels(SuiteState suite, IReadOnlyList<string> productIds)
        => [.. suite.Data.Labels.Where(label => label.ProductId is null || productIds.Contains(label.ProductId))
            .Select(label => new Label { Id = label.Id, Name = label.Name, Color = label.Color, ProductId = label.ProductId })];

    /// <inheritdoc />
    public ChangeView ChangePage(ChangeRef item, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = item;
        string? viewer = caller.Id;
        bool Has(string key)
            => access.Has(suite.Data, viewer, key, product);
        JobData? job = suite.Jobs.Find(change.JobId);
        string? agentId = agents.Of(suite, change);
        AgentUse use = new() { UserId = viewer, Product = product, Line = change.LineId is null ? null : briefs.LineOf(suite, change) };
        Person Of(string? id)
            => people.Person(id, suite.Data, product);
        bool runs = Has(PermissionKeys.RunAi);
        bool seesWork = Has(PermissionKeys.SeeWork);
        bool isMine = viewer is not null && change.ReporterId == viewer && Has(PermissionKeys.Report);
        string? Named(string? text)
            => text is null ? null : voices.Named(text);
        DateTimeOffset now = time.GetUtcNow();
        bool mayPrompt = Has(PermissionKeys.EditPrompts);
        Prompt View(PromptData prompt, bool canEdit)
            => new()
            {
                Id = prompt.Id,
                Text = prompt.Text,
                Author = prompt.IsOfCycle ? Mission(suite, change) : Of(prompt.AuthorId),
                Attachments = Attachments(suite, prompt.AttachmentIds, caller),
                Quotes = Quotes(suite, product, prompt.Quotes, caller),
                Answers = Answers(suite, product, prompt.Answers),
                LockedBy = prompt.LockedById is not null && prompt.LockedUntil > now ? Of(prompt.LockedById) : null,
                CanEdit = canEdit,
                IsShared = !prompt.IsPrivate,
                CanShare = mayPrompt && prompt.IsPrivate && prompt.Owner == viewer,
                IsFirst = prompt.IsFirst,
            };

        List<ChangeData> merging = [.. suite.Changes.Peek().Where(other => other.State == ChangeState.Merging && other.LineId == change.LineId).OrderBy(other => other.MergeRequested)];
        bool isQueued = change.State == ChangeState.Merging && job?.Delivered is null;
        int position = isQueued ? merging.IndexOf(change) + 1 : 0;
        string family = change.OriginalId ?? change.Id;
        return new()
        {
            Summary = Change(suite, change, caller),
            Can = access.Can(suite.Data, viewer, product),
            Comments = Comments(suite, product, change.Comments, caller),
            Thread = !seesWork ? [] : [.. change.Thread.Select(entry => new ThreadEntry
            {
                Id = entry.Id,
                Kind = entry.Kind,
                Author = entry.IsOfCycle ? Mission(suite, change) : Of(entry.AuthorId),
                // What people sent stands as they wrote it; marks are read only in what the AI and Dev wrote.
                Text = entry.Kind switch { ThreadEntryKind.Prompt => entry.Text, ThreadEntryKind.Note => voices.Named(entry.Text), _ => voices.NamedInMarkdown(entry.Text) },
                Time = entry.Time,
                Quotes = Quotes(suite, product, entry.Quotes, caller),
                Answers = Answers(suite, product, entry.Answers),
                Attachments = Attachments(suite, entry.AttachmentIds, caller),
                AgentName = entry.AgentName,
                EngineOwner = entry.EngineOwnerId is null ? null : Of(entry.EngineOwnerId),
                Alterations = Has(PermissionKeys.SeeFiles) ? entry.Alterations : [],
                // What was still under way when its work ended was stopped with it.
                Helper = entry.Helper is not { } helper ? null : new()
                {
                    AgentName = helper.AgentName,
                    State = helper.State == HelperState.Working && helper.JobId != change.JobId ? HelperState.Stopped : helper.State,
                    Problem = helper.Problem,
                },
            })],
            Prepared = !seesWork ? [] : [.. change.Prepared.Where(prompt => prompt.IsSeenBy(viewer)).Select(prompt => View(prompt, mayPrompt))],
            Queued = !seesWork ? [] : [.. change.Queued.Select(prompt => View(prompt, runs))],
            Pause = !seesWork || change.State != ChangeState.Paused || change.Pause is not { } pause ? null : new()
            {
                Reason = voices.Named(pause.Reason),
                IsFailure = pause.IsFailure,
                ResumeAt = pause.ResumeAt ?? (pause.IsLimit && agentId is not null ? agents.Usage(suite, agentId, use with { UserId = pause.UserId }).Resets : null),
                ResumeBelowUsage = pause.BelowUsage,
                AutoResumes = AutoResumes(pause),
            },
            Loop = !seesWork || change.Loop is not { } loop ? null : new() { Text = loop.Text, IntervalMinutes = loop.IntervalMinutes, MaxRuns = loop.MaxRuns, Until = loop.Until, Runs = loop.Runs },
            Agent = !runs || agentId is null ? null : Agent(suite, change, agentId, use, job),
            Agents = !runs ? [] : agentViews.Choices(suite, use, change.AgentId),
            SideChatAgentIds = runs ? agents.Set(suite, DefaultUse.SideChats, product) : [],
            CanWithdraw = isQueued && Has(PermissionKeys.Merge),
            CanBanReporter = MayBan(suite, caller, change.ReporterId),
            CanSetMode = runs && change.State is not (ChangeState.Merging or ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled)
                && (agentId is null || agents.Find(suite, agentId) is null || (viewer is not null && agents.MayPrompt(suite, change, agentId, viewer))),
            CheckpointTime = Has(PermissionKeys.SeeFiles) ? change.CheckpointTime : null,
            CheckpointBehind = seesWork && change.CheckpointBehind,
            AutoComplete = seesWork && change.AutoComplete,
            AutoMerge = seesWork && change.AutoMerge,
            AutoUpdateMinutes = seesWork ? change.AutoUpdateMinutes : null,
            StatusMinutes = seesWork ? suite.StatusMinutes(change) : 0,
            ConfirmsPrompts = seesWork && change.ConfirmsPrompts,
            DiscussionLocked = change.DiscussionLocked,
            CancelReason = change.CancelReason,
            DuplicateOf = suite.Changes.Find(change.DuplicateOf) is { } original ? Link(suite, original) : null,
            FailureReason = seesWork ? Named(change.FailureReason) : null,
            RejectionReason = !seesWork || change.State is ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled ? null : Named(change.RejectionReason),
            UpdateFailure = !seesWork || change.State is ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled ? null : Named(change.UpdateFailure),
            IsUpdateWaiting = seesWork && change is { UpdateAfter.Length: > 0, JobId: null, State: not (ChangeState.Merging or ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled) },
            QueuePosition = seesWork ? position : 0,
            Activity = !seesWork ? null : job?.Activity is { Length: > 0 } activity ? activity
                : job is not null ? job.Delivered is null ? "Waiting for the runner" : "Starting"
                : change.State == ChangeState.Merging ? change.MergeRetryAt > now ? "Waiting for a usage limit"
                    : position == 1 && !agents.For(suite, DefaultUse.Merges, product).SelectMany(group => group).Any(item => agents.IsAvailable(suite, item, use with { UserId = null })) ? "Waiting for an agent"
                    : "Waiting in the merge queue"
                : null,
            Dependencies = Dependencies(suite, change, caller),
            FollowUps = FollowUps(suite, change, caller),
            Related = [.. suite.Changes.Peek().Where(other => other.Id != change.Id && (other.OriginalId ?? other.Id) == family)
                .OrderBy(other => other.Number)
                .Select(other => new ReplicatedChange
                {
                    ChangeId = other.Id,
                    Number = other.Number,
                    Title = other.Title,
                    Address = addresses.Change(suite, other),
                    LineName = suite.Lines.Find(other.LineId) is { } on ? Line(suite, on).Name : null,
                    IsOriginal = other.Id == family,
                    State = other.State,
                })],
            Credits = [.. change.CreditIds.Select(Of).OrderBy(person => person.Name)],
            ReleaseVersion = suite.Releases.Find(change.ReleaseId)?.Version,
            Report = change.Report,
            ReportAttachments = Attachments(suite, change.ReportAttachmentIds, caller),
            CompatibilityWarning = seesWork ? change.CompatibilityWarning : null,
            ReportAuthor = change.ReportWriterId is { } writer ? Of(writer) : Reporter(suite, product, change),
            CanEditReport = isMine && change.ReportWriterId is null && (!change.DiscussionLocked || Has(PermissionKeys.Moderate)),
            CanCancel = change.State is ChangeState.Report or ChangeState.Open or ChangeState.Paused or ChangeState.Ready or ChangeState.Complete or ChangeState.Failed
                && (Has(PermissionKeys.Cancel) || (change.State == ChangeState.Report && isMine)),
            IsKept = seesWork && change.IsKept,
            IsCompacted = change.IsCompacted,
            ConflictWarning = Has(PermissionKeys.SeeFiles) ? Conflicts(suite, change) : null,
            HasFiles = change.HasFiles && Has(PermissionKeys.SeeFiles),
        };
    }

    /// <inheritdoc />
    public IReadOnlyList<Comment> Comments(SuiteState suite, ProductData product, IReadOnlyList<CommentData> comments, Caller caller)
    {
        bool mayReport = access.Has(suite.Data, caller.Id, PermissionKeys.Report, product);
        bool moderates = access.Has(suite.Data, caller.Id, PermissionKeys.Moderate, product);
        return [.. comments.Select(comment => new Comment
        {
            Id = comment.Id,
            Author = people.Person(comment.AuthorId, suite.Data, product),
            Text = comment.Text,
            Time = comment.Time,
            Attachments = Attachments(suite, comment.AttachmentIds, caller),
            File = comment.File,
            Line = comment.Line,
            CanEdit = comment.AuthorId == caller.Id && mayReport,
            CanDelete = (comment.AuthorId == caller.Id && mayReport) || moderates,
            CanBan = MayBan(suite, caller, comment.AuthorId),
        })];
    }

    /// <inheritdoc />
    public IReadOnlyList<Quote> Quotes(SuiteState suite, ProductData product, IReadOnlyList<QuoteData> quotes, Caller caller)
        => [.. quotes.Select(quote => new Quote
        {
            Id = quote.Id,
            Author = people.Person(quote.AuthorId, suite.Data, product),
            Role = quote.AuthorRole,
            Text = quote.Text,
            Attachments = Attachments(suite, quote.AttachmentIds, caller),
            File = quote.File,
            Line = quote.Line,
        })];

    private bool MayBan(SuiteState suite, Caller caller, string userId)
        => caller.Id is { } viewer && people.Find(userId) is not null && roles.MayBan(suite.Data, viewer, userId);

    private Person Reporter(SuiteState suite, ProductData product, ChangeData change)
        => change.ReporterId.Length == 0 && change.CycleName is not null ? Mission(suite, change) : people.Person(change.ReporterId, suite.Data, product);

    // No person, but named as one is beside what it did.
    private Person Mission(SuiteState suite, ChangeData change)
        => new() { Id = "", Name = cycles.Find(suite, change.CycleId)?.Cycle.Name ?? change.CycleName ?? "A mission" };

    private IReadOnlyList<AttachedAnswer> Answers(SuiteState suite, ProductData product, IReadOnlyList<AnswerData> answers)
        => [.. answers.Select(answer => new AttachedAnswer
        {
            Id = answer.Id,
            Asker = people.Person(answer.AskerId, suite.Data, product),
            Question = answer.Question,
            Answer = voices.NamedInMarkdown(answer.Answer),
            FilesTime = answer.FilesTime,
        })];

    private ChangeAgent Agent(SuiteState suite, ChangeData change, string agentId, AgentUse use, JobData? job)
    {
        AgentData? found = agents.Find(suite, agentId);
        AddedData? added = suite.Data.Added.GetValueOrDefault(agentId);
        return new()
        {
            AgentId = agentId,
            Name = agents.Name(suite, agentId),
            Usage = agents.Usage(suite, agentId, use, job?.EngineId ?? change.Target?.EngineId),
            IsDefault = change.AgentId is null,
            IsWaiting = change.State == ChangeState.Paused && change.Pause is { IsLimit: true },
            IsGone = found is null,

            // Only the owner of an agent that is not shared says whether others may go on with the change.
            OthersCanUse = added is { IsShared: false } && found?.OwnerId == use.UserId ? change.OthersCanUse ?? added.OthersCanUse : null,
        };
    }

    private bool Sees(SuiteState suite, Caller caller, ChangeData change)
        => access.Has(suite.Data, caller.Id, PermissionKeys.SeeChanges, suite.Products.Find(change.ProductId));

    private ChangeLink Link(SuiteState suite, ChangeData change)
        => new() { ChangeId = change.Id, Number = change.Number, Title = change.Title, Address = addresses.Change(suite, change) };

    private string? OtherProduct(SuiteState suite, ChangeData change, ChangeData from)
        => change.ProductId == from.ProductId ? null : suite.Products.Find(change.ProductId)?.Name;

    private IReadOnlyList<ChangeDependency> Dependencies(SuiteState suite, ChangeData change, Caller caller)
    {
        List<ChangeDependency> shown = [];
        foreach (DependencyData dependency in change.Dependencies)
        {
            if (suite.Changes.Find(dependency.ChangeId) is not { } on)
            {
                continue;
            }

            bool sees = Sees(suite, caller, on);
            shown.Add(new()
            {
                ChangeId = on.Id,
                Strict = dependency.Strict,
                IsMet = on.State is ChangeState.Merged or ChangeState.Released && !change.Missing.Contains(on.Id),
                Link = sees ? Link(suite, on) : null,
                ProductName = sees ? OtherProduct(suite, on, change) : null,
                State = on.State,
            });
        }

        return shown;
    }

    private IReadOnlyList<FollowUp> FollowUps(SuiteState suite, ChangeData root, Caller caller)
    {
        List<FollowUp> shown = [];
        HashSet<string> seen = [root.Id];
        void Add(ChangeData on, int depth)
        {
            foreach (ChangeData change in dependencies.Dependents(suite, on.Id))
            {
                // One that waits on several of the tree is listed once.
                if (!Sees(suite, caller, change) || !seen.Add(change.Id))
                {
                    continue;
                }

                shown.Add(new()
                {
                    Link = Link(suite, change),
                    ProductName = OtherProduct(suite, change, root),
                    State = change.State,
                    Strict = change.Dependencies.Any(dependency => dependency.ChangeId == on.Id && dependency.Strict),
                    Depth = depth,
                });
                Add(change, depth + 1);
            }
        }

        Add(root, 0);
        return shown;
    }

    /// <inheritdoc />
    public ReleaseSummary Release(SuiteState suite, ReleaseData release)
        => new()
        {
            Id = release.Id,
            Address = addresses.Release(suite, release),
            ProductId = release.ProductId,
            LineId = release.LineId,
            Version = release.Version,
            Time = release.Time,
            State = release.State,
            IsRetired = release.IsRetired,
            Deploy = release.Deploy,
        };

    /// <inheritdoc />
    public IReadOnlyList<Attachment> Attachments(SuiteState suite, IEnumerable<string> ids, Caller caller)
        => [.. ids.Select(suite.Attachments.Find).OfType<AttachmentData>().Select(file => new Attachment
        {
            Id = file.Id,
            Name = file.Name,
            Size = file.Size,
            IsImage = images.Contains(Path.GetExtension(file.Name).ToLowerInvariant()),
            Url = $"{caller.AppUrl.TrimEnd('/')}/{DevRoutes.Attachments}/{file.Id}",
        })];

    private bool AutoResumes(PauseData? pause)
        => pause is not null && (pause.ResumeAt is not null || pause.BelowUsage is not null || pause.IsLimit || pause.IsMaintenance);

    private string? Conflicts(SuiteState suite, ChangeData change)
    {
        if (change.BinaryPaths.Count == 0 || change.State is ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled)
        {
            return null;
        }

        string[] found = [.. suite.Changes.Peek()
            .Where(other => other.Id != change.Id && other.ProductId == change.ProductId && other.State is not (ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled))
            .SelectMany(other => other.BinaryPaths.Intersect(change.BinaryPaths).Select(path => $"#{other.Number} also alters {path}"))];
        return found.Length == 0 ? null : $"{string.Join(". ", found)}. Such files cannot be merged, only chosen between.";
    }
}
