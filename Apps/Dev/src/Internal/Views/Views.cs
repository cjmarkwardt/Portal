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

    /// <summary>The engines a user may use on a product.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="userId">The user.</param>
    /// <returns>The engines.</returns>
    IReadOnlyList<EngineChoice> Engines(SuiteState suite, ProductData product, string? userId);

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

    /// <summary>The usage of the engine a change is locked to.</summary>
    /// <param name="item">The change.</param>
    /// <param name="userId">Who looks.</param>
    /// <returns>The usage, or null when it has no engine or they may not see its usage.</returns>
    EngineUse? Usage(ChangeRef item, string? userId);

    /// <summary>A release in a list.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="release">The release.</param>
    /// <returns>The result.</returns>
    ReleaseSummary Release(SuiteState suite, ReleaseData release);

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
/// <param name="briefs">The engines of changes.</param>
/// <param name="limits">The engine limits.</param>
/// <param name="releases">The releases.</param>
/// <param name="time">The clock.</param>
/// <param name="addresses">The readable addresses.</param>
/// <param name="dependencies">What changes wait on.</param>
/// <param name="engines">The suites' engines.</param>
internal sealed class Views(IAccess access, IPeople people, IBriefs briefs, IEngineLimits limits, IReleases releases, TimeProvider time, IAddresses addresses, IDependencies dependencies, IEngines engines) : IViews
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
            IsPausing = suite.Jobs.Find(change.JobId) is { Pausing: true, Restart: false, Kind: not JobKind.Update },
            IsUpdating = suite.Jobs.Find(change.JobId) is { Kind: JobKind.Update },
            Behind = change.State is ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled ? 0 : change.Missing.Count,
            WaitsOn = [.. unmet.Select(item => Sees(suite, caller, item.On) ? dependencies.Name(suite, item.On, change) : "a change you cannot see")],
            IsHeld = unmet.Any(item => item.Dependency.Strict),
            AutoResumes = change.State == ChangeState.Paused && AutoResumes(change.Pause),
            LabelIds = [.. change.LabelIds],
            Reporter = people.Person(change.ReporterId),
            Updated = change.Updated,
            Unread = caller.Id is { } id && (!change.Seen.TryGetValue(id, out DateTimeOffset seen) || seen < change.Updated),
            Tracked = caller.Id is { } tracker && change.TrackerIds.Contains(tracker) && !change.UntrackerIds.Contains(tracker),
            Comments = change.Comments.Count,
        };
    }

    /// <inheritdoc />
    public IReadOnlyList<EngineChoice> Engines(SuiteState suite, ProductData product, string? userId)
        => [.. engines.Of(suite).Where(engine => access.MayUse(suite.Data, userId, engine, product)).Select(Choice)];

    private EngineChoice Choice(EngineData engine)
        => new() { Id = engine.Id, Name = engine.Name, Provider = engine.Provider, IsLocal = engine.IsLocal, Models = engine.Models, DefaultModel = engine.DefaultModel, DefaultEffort = engine.DefaultEffort };

    // The engine a change is on is offered to whoever may go on with it, though they could not put a change on it.
    private IReadOnlyList<EngineChoice> Choices(SuiteState suite, ProductData product, string? userId, ChangeData change)
    {
        IReadOnlyList<EngineChoice> choices = Engines(suite, product, userId);
        return engines.Find(suite, change.EngineId) is { } held && choices.All(choice => choice.Id != held.Id) && access.MayGoOn(suite.Data, userId, held, product)
            ? [.. choices, Choice(held)]
            : choices;
    }

    /// <inheritdoc />
    public IReadOnlyList<Label> Labels(SuiteState suite, IReadOnlyList<string> productIds)
        => [.. suite.Data.Labels.Where(label => label.ProductId is null || productIds.Contains(label.ProductId))
            .Select(label => new Label { Id = label.Id, Name = label.Name, Color = label.Color, ProductId = label.ProductId })];

    /// <inheritdoc />
    public EngineUse? Usage(ChangeRef item, string? userId)
    {
        (SuiteState suite, ProductData product, ChangeData change) = item;
        if (change.EngineId is null || briefs.EngineOf(suite, change) is not { } engine)
        {
            return null;
        }

        // Those who manage an engine or may use it see its usage.
        bool manages = engine.IsLocal ? engine.OwnerId == userId : access.Has(suite.Data, userId, PermissionKeys.ManageEngines);
        return !manages && !access.MayUse(suite.Data, userId, engine, product) ? null : new()
        {
            Windows = limits.Windows(engine),
            LimitPercent = engine.LimitPercent,
            LimitTokens = engine.LimitTokens,
            LimitPeriodHours = engine.LimitPeriodHours,
        };
    }

    /// <inheritdoc />
    public ChangeView ChangePage(ChangeRef item, Caller caller)
    {
        (SuiteState suite, ProductData product, ChangeData change) = item;
        string? viewer = caller.Id;
        bool Has(string key)
            => access.Has(suite.Data, viewer, key, product);
        JobData? job = suite.Jobs.Find(change.JobId);
        EngineData? engine = briefs.EngineOf(suite, change);
        DateTimeOffset now = time.GetUtcNow();
        bool mayPrompt = Has(PermissionKeys.EditPrompts);
        Prompt View(PromptData prompt, bool canEdit)
            => new()
            {
                Id = prompt.Id,
                Text = prompt.Text,
                Author = people.Person(prompt.AuthorId),
                Attachments = Attachments(suite, prompt.AttachmentIds, caller),
                LockedBy = prompt.LockedById is not null && prompt.LockedUntil > now ? people.Person(prompt.LockedById) : null,
                CanEdit = canEdit,
                IsFirst = prompt.IsFirst,
            };
        bool MayEdit(PromptData prompt)
            => mayPrompt || (viewer is not null && Has(PermissionKeys.Report)
                && ((prompt.IsFirst && change.ReporterId == viewer) || prompt.EditorIds.Contains(viewer) || change.EditorIds.Contains(viewer)));

        List<ChangeData> merging = [.. suite.Changes.Where(other => other.State == ChangeState.Merging && other.LineId == change.LineId).OrderBy(other => other.MergeRequested)];
        int position = change.State == ChangeState.Merging && job is null ? merging.IndexOf(change) + 1 : job?.Position ?? 0;
        string family = change.OriginalId ?? change.Id;
        return new()
        {
            Summary = Change(suite, change, caller),
            Can = access.Can(suite.Data, viewer, product),
            Comments = [.. change.Comments.Select(comment => new Comment
            {
                Id = comment.Id,
                Author = people.Person(comment.AuthorId),
                Text = comment.Text,
                Time = comment.Time,
                Attachments = Attachments(suite, comment.AttachmentIds, caller),
                File = comment.File,
                Line = comment.Line,
                CanEdit = comment.AuthorId == viewer && Has(PermissionKeys.Report),
                CanDelete = (comment.AuthorId == viewer && Has(PermissionKeys.Report)) || Has(PermissionKeys.Moderate),
            })],
            Thread = [.. change.Thread.Select(entry => new ThreadEntry
            {
                Id = entry.Id,
                Kind = entry.Kind,
                Author = people.Person(entry.AuthorId),
                Text = entry.Text,
                Time = entry.Time,
                Attachments = Attachments(suite, entry.AttachmentIds, caller),
                EngineName = entry.EngineName,
            })],
            Prepared = [.. change.Prepared.Select(prompt => View(prompt, MayEdit(prompt)))],
            Queued = [.. change.Queued.Select(prompt => View(prompt, Has(PermissionKeys.RunAi)))],
            Pause = change.State != ChangeState.Paused || change.Pause is not { } pause ? null : new()
            {
                Reason = pause.Reason,
                IsFailure = pause.IsFailure,
                ResumeAt = pause.ResumeAt ?? (pause.IsLimit && engine is not null ? limits.RoomAt(engine) : null),
                ResumeBelowUsage = pause.BelowUsage,
                AutoResumes = AutoResumes(pause),
            },
            Loop = change.Loop is not { } loop ? null : new() { Text = loop.Text, IntervalMinutes = loop.IntervalMinutes, MaxRuns = loop.MaxRuns, Until = loop.Until, Runs = loop.Runs },
            EngineId = change.EngineId,
            Model = change.Model ?? job?.Model,
            Effort = change.Effort ?? job?.Effort,
            Usage = Usage(item, viewer),
            Engines = !Has(PermissionKeys.RunAi) ? [] : Choices(suite, product, viewer, change),
            DefaultEngineId = briefs.DefaultEngine(suite, product) is { } usual && Has(PermissionKeys.RunAi) && access.MayUse(suite.Data, viewer, usual, product) ? usual.Id : null,
            CheckpointTime = change.CheckpointTime,
            CheckpointBehind = change.CheckpointBehind,
            IsMoving = change.MoveEngineId is not null,
            AutoComplete = change.AutoComplete,
            AutoMerge = change.AutoMerge,
            DiscussionLocked = change.DiscussionLocked,
            CancelReason = change.CancelReason,
            DuplicateOf = suite.Changes.Find(change.DuplicateOf) is { } original ? Link(suite, original) : null,
            FailureReason = change.FailureReason,
            RejectionReason = change.State is ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled ? null : change.RejectionReason,
            UpdateFailure = change.State is ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled ? null : change.UpdateFailure,
            QueuePosition = position,
            Activity = job?.Activity is { Length: > 0 } activity ? activity
                : job is not null ? job.ComputerId is not null && job.Delivered is null ? "Waiting for the computer" : "Starting"
                : change.State == ChangeState.Merging ? change.MergeRetryAt > now ? "Waiting for the engine's usage limit" : "Waiting in the merge queue"
                : null,
            Dependencies = Dependencies(suite, change, caller),
            FollowUps = FollowUps(suite, change, caller),
            Related = [.. suite.Changes.Where(other => other.Id != change.Id && (other.OriginalId ?? other.Id) == family)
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
            Credits = [.. change.CreditIds.Select(people.Person).OrderBy(person => person.Name)],
            ReleaseVersion = suite.Releases.Find(change.ReleaseId)?.Version,
            Report = change.Report,
            ReportAttachments = Attachments(suite, change.ReportAttachmentIds, caller),
            CompatibilityWarning = change.CompatibilityWarning,
            ConflictWarning = Has(PermissionKeys.SeeFiles) ? Conflicts(suite, change) : null,
            HasFiles = change.HasFiles && Has(PermissionKeys.SeeFiles),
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
        => pause is not null && (pause.ResumeAt is not null || pause.BelowUsage is not null || pause.IsLimit);

    private string? Conflicts(SuiteState suite, ChangeData change)
    {
        if (change.BinaryPaths.Count == 0 || change.State is ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled)
        {
            return null;
        }

        string[] found = [.. suite.Changes
            .Where(other => other.Id != change.Id && other.ProductId == change.ProductId && other.State is not (ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled))
            .SelectMany(other => other.BinaryPaths.Intersect(change.BinaryPaths).Select(path => $"#{other.Number} also alters {path}"))];
        return found.Length == 0 ? null : $"{string.Join(". ", found)}. Such files cannot be merged, only chosen between.";
    }
}
