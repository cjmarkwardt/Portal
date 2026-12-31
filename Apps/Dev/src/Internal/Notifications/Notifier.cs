namespace Markwardt.Portal.Dev;

/// <summary>
/// Tells people what happened, through the notices of the portal. Each only within <see cref="IStore.Run{T}" />, and
/// done once that change is saved.
/// </summary>
internal interface INotifier
{
    /// <summary>Tells people of something.</summary>
    /// <param name="suite">The suite it is of, whose banned are told nothing, or <see langword="null" />.</param>
    /// <param name="notice">The notice, whose title and text may name people by mark.</param>
    /// <param name="userIds">Who.</param>
    void Tell(SuiteState? suite, PortalNotice notice, IEnumerable<string> userIds);

    /// <summary>Takes back what was told of a thing, to everyone.</summary>
    /// <param name="thing">The thing.</param>
    /// <param name="kind">Only of this kind.</param>
    void Withdraw(string thing, string? kind = null);

    /// <summary>Takes back what was told of a suite and what is in it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">From whom only.</param>
    void Withdraw(SuiteState suite, string? userId = null);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="portal">The portal.</param>
/// <param name="voices">Puts current names in place of marks.</param>
internal sealed class Notifier(IStore store, [FromKeyedServices(DevModule.Key)] IPortal portal, IVoices voices) : INotifier
{
    /// <inheritdoc />
    public void Tell(SuiteState? suite, PortalNotice notice, IEnumerable<string> userIds)
    {
        // Those banned from the suite are told nothing of it, whoever asks to tell them.
        List<string> users = [.. userIds.Where(userId => userId.Length > 0 && suite?.Data.Banned.Contains(userId) != true).Distinct()];
        if (users.Count == 0)
        {
            return;
        }

        PortalNotice named = notice with
        {
            Title = voices.Named(notice.Title),
            Text = voices.Named(notice.Text),
            Scope = suite?.Id ?? "",
            Names = [.. voices.Marked($"{notice.Title} {notice.Text}")],
        };
        store.Defer(cancellation => portal.Notices.Send(named, users, cancellation));
    }

    /// <inheritdoc />
    public void Withdraw(string thing, string? kind = null)
        => store.Defer(cancellation => portal.Notices.Withdraw(thing, kind: kind, cancellation: cancellation));

    /// <inheritdoc />
    public void Withdraw(SuiteState suite, string? userId = null)
    {
        string scope = suite.Id;
        store.Defer(cancellation => portal.Notices.Withdraw(scope: scope, userId: userId, cancellation: cancellation));
    }
}
