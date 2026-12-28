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

    /// <summary>An action.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="action">The action.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    ActionInfo Action(SuiteState suite, ProductData product, ActionData action, Caller caller);

    /// <summary>Attached files.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="ids">The ids.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The result.</returns>
    IReadOnlyList<Attachment> Attachments(SuiteState suite, IEnumerable<string> ids, Caller caller);

    /// <summary>A computer.</summary>
    /// <param name="computer">The computer.</param>
    /// <returns>The result.</returns>
    Computer Computer(ComputerData computer);
}

/// <inheritdoc />
/// <param name="access">The permissions.</param>
/// <param name="people">The users.</param>
/// <param name="briefs">The engines of changes.</param>
/// <param name="limits">The engine limits.</param>
/// <param name="releases">The releases.</param>
/// <param name="actions">The actions.</param>
/// <param name="time">The clock.</param>
/// <param name="addresses">The readable addresses.</param>
internal sealed class Views(IAccess access, IPeople people, IBriefs briefs, IEngineLimits limits, IReleases releases, IActions actions, TimeProvider time, IAddresses addresses) : IViews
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
            IsPausing = suite.Jobs.Find(change.JobId) is { Pausing: true, Restart: false },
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
        => [.. suite.Data.Engines.Where(engine => access.MayUse(suite.Data, userId, engine, product))
            .Select(engine => new EngineChoice { Id = engine.Id, Name = engine.Name, Provider = engine.Provider, IsLocal = engine.IsLocal, Models = engine.Models, DefaultModel = engine.DefaultModel, DefaultEffort = engine.DefaultEffort })];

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
            Engines = !Has(PermissionKeys.RunAi) ? [] : Engines(suite, product, viewer),
            DefaultEngineId = briefs.DefaultEngine(suite, product) is { } usual && Has(PermissionKeys.RunAi) && access.MayUse(suite.Data, viewer, usual, product) ? usual.Id : null,
            CheckpointTime = change.CheckpointTime,
            CheckpointBehind = change.CheckpointBehind,
            IsMoving = change.MoveEngineId is not null,
            AutoComplete = change.AutoComplete,
            AutoMerge = change.AutoMerge,
            DiscussionLocked = change.DiscussionLocked,
            CancelReason = change.CancelReason,
            DuplicateOf = suite.Changes.Find(change.DuplicateOf) is { } original ? new() { ChangeId = original.Id, Number = original.Number, Title = original.Title, Address = addresses.Change(suite, original) } : null,
            FailureReason = change.FailureReason,
            QueuePosition = position,
            Activity = job?.Activity is { Length: > 0 } activity ? activity
                : job is not null ? job.ComputerId is not null && job.Delivered is null ? "Waiting for the computer" : "Starting"
                : change.State == ChangeState.Merging ? change.MergeRetryAt > now ? "Waiting for the engine's usage limit" : "Waiting in the merge queue"
                : null,
            Related = [.. suite.Changes.Where(other => other.Id != change.Id && (other.OriginalId ?? other.Id) == family && other.LineId is not null)
                .OrderBy(other => other.Number)
                .Select(other => new ReplicatedChange { ChangeId = other.Id, Number = other.Number, Address = addresses.Change(suite, other), LineName = Line(suite, suite.Lines.Find(other.LineId)!).Name, State = other.State })],
            Credits = [.. change.CreditIds.Select(people.Person).OrderBy(person => person.Name)],
            ReleaseVersion = suite.Releases.Find(change.ReleaseId)?.Version,
            Report = change.Report,
            CompatibilityWarning = change.CompatibilityWarning,
            ConflictWarning = Has(PermissionKeys.SeeFiles) ? Conflicts(suite, change) : null,
            HasFiles = change.HasFiles && Has(PermissionKeys.SeeFiles),
            Actions = change.HasCopy && change.State is not (ChangeState.Merged or ChangeState.Released)
                ? [.. product.Actions.Where(action => actions.MayRun(suite, product, action, viewer)).Select(action => Action(suite, product, action, caller))]
                : [],
        };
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
    public ActionInfo Action(SuiteState suite, ProductData product, ActionData action, Caller caller)
        => new()
        {
            Id = action.Id,
            ProductId = product.Id,
            Name = action.Name,
            Script = action.Script,
            Kind = action.Kind,
            IsRemote = action.IsRemote,
            RoleIds = access.Has(suite.Data, caller.Id, PermissionKeys.ManageActions, product) && action.Kind == ActionKind.Custom
                ? [.. access.Ladder(suite.Data).Concat(suite.Data.Roles.Where(role => role.IsSide && (role.ProductId is null || role.ProductId == product.Id)).Select(role => role.Id))
                    .Where(column => column != Roles.Owner && access.Granted(suite.Data, product, column, PermissionKeys.Action + action.Id))]
                : [],
            CanRun = actions.MayRun(suite, product, action, caller.Id),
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

    /// <inheritdoc />
    public Computer Computer(ComputerData computer)
        => new()
        {
            Id = computer.Id,
            Name = computer.Name,
            Platform = computer.Platform,
            LastSeen = computer.LastSeen,
            IsOnline = computer.LastSeen > time.GetUtcNow().AddMinutes(-2),
            IsIsolationReady = computer.IsIsolationReady,
            IsolationProblem = computer.IsolationProblem,
        };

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
