namespace Markwardt.Portal.Dev;

/// <summary>A change a cycle picked.</summary>
internal sealed record CyclePickData
{
    /// <summary>The change, which may be gone.</summary>
    public string ChangeId { get; set; } = "";

    /// <summary>Its number.</summary>
    public int Number { get; set; }

    /// <summary>Its title, as it last was once the change is gone.</summary>
    public string Title { get; set; } = "";

    /// <summary>When it was picked.</summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>What had become of the change when it was deleted, or null while it is there.</summary>
    public string? Outcome { get; set; }

    /// <summary>Why the change was cancelled, kept once it is gone.</summary>
    public string? Reason { get; set; }

    /// <summary>Who gave that reason, which goes with what they wrote.</summary>
    public string? ReasonById { get; set; }

    /// <summary>Whether the planner is told of it only in the summary of older picks.</summary>
    public bool IsFolded { get; set; }
}
