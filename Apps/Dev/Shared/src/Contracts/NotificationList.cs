namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Notifications.
/// </summary>
public sealed record NotificationList
{
    /// <summary>Newest first.</summary>
    public IReadOnlyList<Notification> Notifications { get; init; } = [];
}
