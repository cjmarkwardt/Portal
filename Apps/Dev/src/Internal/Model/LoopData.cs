namespace Markwardt.Portal.Dev;

/// <summary>A loop.</summary>
internal sealed record LoopData
{
    /// <summary>The prompt.</summary>
    public string Text { get; set; } = "";

    /// <summary>Minutes between runs.</summary>
    public int IntervalMinutes { get; set; }

    /// <summary>How many at most.</summary>
    public int? MaxRuns { get; set; }

    /// <summary>When it ends.</summary>
    public DateTimeOffset? Until { get; set; }

    /// <summary>Runs made.</summary>
    public int Runs { get; set; }

    /// <summary>Whose authority it has.</summary>
    public string UserId { get; set; } = "";

    /// <summary>Gets or sets the role its owner had when they set it up.</summary>
    public Role Role { get; set; }

    /// <summary>When last run.</summary>
    public DateTimeOffset? LastRun { get; set; }
}
