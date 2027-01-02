namespace Markwardt.Portal.Dev;

/// <summary>Requests about the discussion of a change or of a mission.</summary>
/// <param name="guard">Finds things.</param>
/// <param name="access">The permissions.</param>
/// <param name="cycles">The missions.</param>
/// <param name="machine">Notes that a change was altered.</param>
/// <param name="attachments">The attached files.</param>
/// <param name="limits">The daily limits of those with no role.</param>
/// <param name="voices">Names people.</param>
/// <param name="time">The clock.</param>
internal sealed class CommentHandlers(IGuard guard, IAccess access, ICycles cycles, IChangeMachine machine, IAttachments attachments, IPostLimits limits, IVoices voices, TimeProvider time) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Do<AddComment>(Add);
        rpc.Do<EditComment>(Edit);
        rpc.Do<DeleteComment>(Delete);
        rpc.Do<LockDiscussion>((request, caller) =>
        {
            Place place = Find(request.ChangeId, request.CycleId, caller);
            guard.Require(place.Suite, caller, PermissionKeys.Moderate, place.Product);
            if (place.Change is { } change)
            {
                change.DiscussionLocked = request.Locked;
            }
            else
            {
                place.Run!.DiscussionLocked = request.Locked;
            }
        });
    }

    private Place Find(string? changeId, string? cycleId, Caller caller)
    {
        if (changeId is not null || cycleId is null)
        {
            (SuiteState suite, ProductData product, ChangeData change) = guard.Change(changeId ?? "", caller);
            return new() { Suite = suite, Product = product, Change = change, Comments = change.Comments, IsLocked = change.DiscussionLocked };
        }

        (SuiteState around, ProductData of, CycleData cycle) = guard.Cycle(cycleId, caller);
        CycleRunData run = cycles.Run(around, cycle);
        return new() { Suite = around, Product = of, Run = run, Comments = run.Comments, IsLocked = run.DiscussionLocked };
    }

    private void RequireWriter(Place place, Caller caller)
    {
        caller.Require();
        guard.Require(place.Suite, caller, PermissionKeys.Report, place.Product);
        guard.Active(place.Suite, place.Product);
    }

    private void RequireUnlocked(Place place, Caller caller)
    {
        if (place.IsLocked && !access.Has(place.Suite.Data, caller.Id, PermissionKeys.Moderate, place.Product))
        {
            throw DevException.Forbidden("The discussion is locked.");
        }
    }

    private void Add(AddComment request, Caller caller)
    {
        Place place = Find(request.ChangeId, request.CycleId, caller);
        RequireWriter(place, caller);
        RequireUnlocked(place, caller);
        string userId = caller.Require().Id;
        if (string.IsNullOrWhiteSpace(request.Text) && request.AttachmentIds.Count == 0)
        {
            throw new DevException("The comment is empty.");
        }

        if (request.File is not null)
        {
            guard.Require(place.Suite, caller, PermissionKeys.SeeFiles, place.Product);
        }

        attachments.Check(place.Suite, userId, request.AttachmentIds);
        limits.Take(place.Suite, place.Product, caller, false);
        place.Comments.Add(new()
        {
            Id = Ids.New(),
            AuthorId = userId,
            AuthorRole = access.Actual(() => access.RoleOf(place.Suite.Data, userId, place.Product)),
            Text = request.Text,
            Time = time.GetUtcNow(),
            AttachmentIds = [.. request.AttachmentIds],
            File = place.Change is null ? null : request.File,
            Line = place.Change is null ? null : request.Line,
        });
        if (place.Change is { } change)
        {
            change.CreditIds.Add(userId);
            machine.Touch(change, userId);
            machine.Activity(place.Suite, change, $"{voices.Mark(userId)} commented", userId);
        }
    }

    private void Edit(EditComment request, Caller caller)
    {
        Place place = Find(request.ChangeId, request.CycleId, caller);
        CommentData comment = place.Comments.FirstOrDefault(item => item.Id == request.CommentId) ?? throw DevException.Missing("The comment");
        RequireWriter(place, caller);
        if (comment.AuthorId != caller.Id)
        {
            throw DevException.Forbidden("Only its author edits a comment.");
        }

        RequireUnlocked(place, caller);
        if (string.IsNullOrWhiteSpace(request.Text) && comment.AttachmentIds.Count == 0)
        {
            throw new DevException("The comment is empty.");
        }

        comment.Text = request.Text;
        comment.AuthorRole = access.Actual(() => access.RoleOf(place.Suite.Data, comment.AuthorId, place.Product));
        if (place.Change is { } change)
        {
            machine.Touch(change, caller.Id);
        }
    }

    private void Delete(DeleteComment request, Caller caller)
    {
        Place place = Find(request.ChangeId, request.CycleId, caller);
        CommentData comment = place.Comments.FirstOrDefault(item => item.Id == request.CommentId) ?? throw DevException.Missing("The comment");
        if (comment.AuthorId != caller.Id || !access.Has(place.Suite.Data, caller.Id, PermissionKeys.Report, place.Product))
        {
            guard.Require(place.Suite, caller, PermissionKeys.Moderate, place.Product);
        }

        place.Comments.Remove(comment);
        if (place.Change is { } change)
        {
            Unquote(change, comment.Id);
        }
        else if (place.Suite.Chats.Find(place.Run?.Id) is { } planner)
        {
            Unquote(planner, comment.Id);
        }
    }

    // The same for what the planner has not answered yet.
    private void Unquote(ChatData planner, string commentId)
    {
        int from = planner.Entries.FindLastIndex(entry => entry.IsAnswer) + 1;
        foreach (ChatEntryData entry in planner.Entries.Skip(from).ToList())
        {
            if (entry.Quotes.RemoveAll(quote => quote.Id == commentId) > 0 && entry.Quotes.Count == 0 && entry.Text.Length == 0)
            {
                planner.Entries.Remove(entry);
            }
        }
    }

    // A deleted comment goes from the prompts not yet sent, and a prompt that was nothing else goes with it.
    private void Unquote(ChangeData change, string commentId)
    {
        bool Emptied(PromptData prompt)
            => prompt.Quotes.RemoveAll(quote => quote.Id == commentId) > 0 && prompt.Quotes.Count == 0 && string.IsNullOrWhiteSpace(prompt.Text) && prompt.AttachmentIds.Count == 0;

        change.Prepared.RemoveAll(Emptied);
        change.Queued.RemoveAll(Emptied);
        if (change.Retry is { } retry && Emptied(retry))
        {
            change.Retry = null;
        }
    }

    // Whose discussion it is: a change's, or a mission's.
    private sealed record Place
    {
        public required SuiteState Suite { get; init; }

        public required ProductData Product { get; init; }

        public ChangeData? Change { get; init; }

        public CycleRunData? Run { get; init; }

        public required List<CommentData> Comments { get; init; }

        public bool IsLocked { get; init; }
    }
}
