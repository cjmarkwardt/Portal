namespace Markwardt.Portal.Dev;

/// <summary>What a cycle did and is at, apart from its settings, with its discussion. Its planner is a chat under the same identifier.</summary>
internal sealed record CycleRunData
{
    /// <summary>The cycle.</summary>
    public required string Id { get; set; }

    /// <summary>The product.</summary>
    public string ProductId { get; set; } = "";

    /// <summary>Every change it picked, oldest first, also those that are gone.</summary>
    public List<CyclePickData> Picks { get; set; } = [];

    /// <summary>In short, the picks that are only told of this way.</summary>
    public string? Older { get; set; }

    /// <summary>What developers want, as the planner last noted it down.</summary>
    public string? Brief { get; set; }

    /// <summary>The last entry of the planner's chat that the brief takes in.</summary>
    public string? BriefUntilId { get; set; }

    /// <summary>The job bringing the brief up to date.</summary>
    public string? BriefJobId { get; set; }

    /// <summary>The job picking changes.</summary>
    public string? PickJobId { get; set; }

    /// <summary>How many times in a row a pick or the brief failed.</summary>
    public int Tries { get; set; }

    /// <summary>When it is tried again.</summary>
    public DateTimeOffset? RetryAt { get; set; }

    /// <summary>Why it failed.</summary>
    public string? Problem { get; set; }

    /// <summary>Whether what was last said to the planner waits for something that can answer.</summary>
    public bool IsAnswerDue { get; set; }

    /// <summary>Its changes that failed since one last became ready or merged, or it was resumed.</summary>
    public HashSet<string> FailedIds { get; set; } = [];

    /// <summary>Whether Hosts were told that it stopped.</summary>
    public bool IsTold { get; set; }

    /// <summary>Its discussion.</summary>
    public List<CommentData> Comments { get; set; } = [];

    /// <summary>Only moderators comment.</summary>
    public bool DiscussionLocked { get; set; }
}
