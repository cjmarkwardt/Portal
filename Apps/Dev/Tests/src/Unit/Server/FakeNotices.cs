namespace Markwardt.Portal.Dev.Tests;

/// <summary>
/// The notices of the portal, as Dev sees them: what each user holds, one of each thing, whatever they have turned on.
/// </summary>
internal sealed class FakeNotices : IPortalNotices
{
    private readonly Lock guard = new();
    private readonly List<(string UserId, PortalNotice Notice)> held = [];
    private readonly List<(string UserId, PortalNotice Notice)> sent = [];

    /// <summary>Gets everything that was sent, in order, taken back or not.</summary>
    public IReadOnlyList<(string UserId, PortalNotice Notice)> Sent
    {
        get
        {
            lock (guard)
            {
                return [.. sent];
            }
        }
    }

    /// <summary>Gets what someone holds, the newest last.</summary>
    public IReadOnlyList<PortalNotice> Of(string userId)
    {
        lock (guard)
        {
            return [.. held.Where(item => item.UserId == userId).Select(item => item.Notice)];
        }
    }

    /// <summary>Forgets all, so that only what comes after is seen.</summary>
    public void Clear()
    {
        lock (guard)
        {
            held.Clear();
            sent.Clear();
        }
    }

    public Task Send(PortalNotice notice, IReadOnlyCollection<string> userIds, CancellationToken cancellation = default)
    {
        lock (guard)
        {
            foreach (string userId in userIds)
            {
                held.RemoveAll(item => item.UserId == userId && item.Notice.Thing == notice.Thing);
                held.Add((userId, notice));
                sent.Add((userId, notice));
            }
        }

        return Task.CompletedTask;
    }

    public Task Withdraw(string? thing = null, string? scope = null, string? userId = null, string? kind = null, CancellationToken cancellation = default)
    {
        lock (guard)
        {
            held.RemoveAll(item => (thing is null || item.Notice.Thing == thing) && (scope is null || item.Notice.Scope == scope)
                && (userId is null || item.UserId == userId) && (kind is null || item.Notice.Kind == kind));
        }

        return Task.CompletedTask;
    }
}
