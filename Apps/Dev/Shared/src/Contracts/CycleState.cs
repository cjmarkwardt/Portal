namespace Markwardt.Portal.Dev.Shared;

/// <summary>Where a mission stands.</summary>
public enum CycleState
{
    /// <summary>It picks changes as it has room for them.</summary>
    Running,

    /// <summary>It goes on by itself once it can.</summary>
    Waiting,

    /// <summary>A developer paused it, or it found nothing worth doing.</summary>
    Paused,

    /// <summary>It goes on once what stopped it is put right.</summary>
    Stopped,

    /// <summary>It made as many changes as it was to.</summary>
    Finished,
}
