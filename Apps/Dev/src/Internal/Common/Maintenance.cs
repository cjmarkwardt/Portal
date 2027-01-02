namespace Markwardt.Portal.Dev;

/// <summary>Whether Dev is to rest, doing nothing in the background and changing nothing: in maintenance, or until an update stays.</summary>
internal interface IMaintenance
{
    /// <summary>Whether the portal is in maintenance, or about to be, or is settling.</summary>
    bool IsOn { get; }

    /// <summary>
    /// Whether an update may still be undone, which takes moments while the portal starts. Agents are only carried over
    /// after it, so until then nothing is done that would use them or write of them.
    /// </summary>
    bool IsSettling { get; }

    /// <summary>Notes that maintenance is about to begin.</summary>
    void Begin();
}

/// <inheritdoc />
/// <param name="portal">The portal, which says whether it is in maintenance and whether its version stays.</param>
/// <param name="time">The clock.</param>
internal sealed class Maintenance([FromKeyedServices(DevModule.Key)] IPortal portal, TimeProvider time) : IMaintenance
{
    // The portal says it is in maintenance once every module has entered it; one that never does is given up on.
    private readonly TimeSpan entering = TimeSpan.FromMinutes(2);
    private readonly Lock gate = new();
    private DateTimeOffset? begun;

    // A version that stays does so until the process ends.
    private volatile bool isSettled;

    /// <inheritdoc />
    public bool IsOn
    {
        get
        {
            if (IsSettling)
            {
                return true;
            }

            lock (gate)
            {
                if (portal.InMaintenance)
                {
                    begun = null;
                    return true;
                }

                return begun is { } at && time.GetUtcNow() - at < entering;
            }
        }
    }

    /// <inheritdoc />
    public bool IsSettling => !(isSettled = isSettled || portal.IsSettled);

    /// <inheritdoc />
    public void Begin()
    {
        lock (gate)
        {
            begun = time.GetUtcNow();
        }
    }
}
