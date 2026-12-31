namespace Markwardt.Portal.Dev;

/// <summary>Whether the portal is in maintenance, when Dev does nothing in the background and writes nothing.</summary>
internal interface IMaintenance
{
    /// <summary>Whether it is in maintenance, or about to be.</summary>
    bool IsOn { get; }

    /// <summary>Notes that maintenance is about to begin.</summary>
    void Begin();
}

/// <inheritdoc />
/// <param name="portal">The portal, which says whether it is in maintenance.</param>
/// <param name="time">The clock.</param>
internal sealed class Maintenance([FromKeyedServices(DevModule.Key)] IPortal portal, TimeProvider time) : IMaintenance
{
    // The portal says it is in maintenance once every module has entered it; one that never does is given up on.
    private readonly TimeSpan entering = TimeSpan.FromMinutes(2);
    private readonly Lock gate = new();
    private DateTimeOffset? begun;

    /// <inheritdoc />
    public bool IsOn
    {
        get
        {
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
    public void Begin()
    {
        lock (gate)
        {
            begun = time.GetUtcNow();
        }
    }
}
