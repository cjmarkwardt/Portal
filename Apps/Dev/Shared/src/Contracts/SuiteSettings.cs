namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's settings.
/// </summary>
public sealed record SuiteSettings
{
    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Who sees products that say nothing else.</summary>
    public Visibility Visibility { get; init; }

    /// <summary>Who gets the source of products that say nothing else.</summary>
    public Source Source { get; init; }

    /// <summary>Reports a day by someone with no role; -1 for no limit.</summary>
    public int ReportLimit { get; init; } = 5;

    /// <summary>Comments a day by someone with no role; -1 for no limit.</summary>
    public int CommentLimit { get; init; } = 20;

    /// <summary>Days after which a merged or cancelled change is compacted; 0 for never.</summary>
    public int CompactDays { get; init; } = 30;

    /// <summary>How often the AI reports status.</summary>
    public int StatusMinutes { get; init; } = 5;
}
