namespace Markwardt.Portal.Dev;

/// <summary>
/// Compacts changes merged or cancelled longer ago than their suite or product says; only within
/// <see cref="IStore.Run{T}" />.
/// </summary>
internal interface ICompactor
{
    /// <summary>
    /// Removes, for good, the AI conversation, prompts, side chats and attached files of what is due, keeping a short summary for
    /// the AI and everything else.
    /// </summary>
    /// <param name="suite">The suite.</param>
    void Compact(SuiteState suite);
}

/// <inheritdoc />
/// <param name="briefs">Sums up the conversation.</param>
/// <param name="jobs">Has runners drop what they keep.</param>
/// <param name="chats">The side chats.</param>
/// <param name="time">The clock.</param>
internal sealed class Compactor(IBriefs briefs, IJobs jobs, ISideChats chats, TimeProvider time) : ICompactor
{
    /// <inheritdoc />
    public void Compact(SuiteState suite)
    {
        DateTimeOffset now = time.GetUtcNow();
        foreach (ChangeData change in suite.Changes.Where(change => IsDue(suite, change, now)).ToList())
        {
            // Summed up first, from what is about to go.
            string summary = briefs.Digest(change);
            change.History = summary;
            change.IsCompacted = true;
            change.Thread.Clear();
            change.Prepared.Clear();
            change.Queued.Clear();
            change.Retry = null;
            change.Loop = null;
            change.Sessions.Clear();
            change.Target = null;
            change.ReportAttachmentIds.Clear();
            foreach (CommentData comment in change.Comments)
            {
                comment.AttachmentIds.Clear();
            }

            chats.DeleteAll(suite, change.Id);
            jobs.Drop(suite, change, false);
        }
    }

    private bool IsDue(SuiteState suite, ChangeData change, DateTimeOffset now)
    {
        DateTimeOffset? over = change.State switch
        {
            ChangeState.Merged or ChangeState.Released => change.Merged,
            ChangeState.Cancelled => change.Cancelled ?? change.Updated,
            _ => null,
        };
        if (over is not { } since || change.IsKept || change.JobId is not null || suite.Products.Find(change.ProductId) is not { } product)
        {
            return false;
        }

        int days = product.CompactDays ?? suite.Data.CompactDays;

        // One taken up again after it was compacted has things to remove once more.
        return days > 0 && since <= now.AddDays(-days)
            && (!change.IsCompacted || change.Thread.Count > 0 || change.Prepared.Count > 0 || change.Queued.Count > 0
                || change.ReportAttachmentIds.Count > 0 || suite.Chats.Peek().Any(chat => chat.ChangeId == change.Id) || change.Comments.Any(comment => comment.AttachmentIds.Count > 0));
    }
}
