namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets who sees a product and gets its source, and what it limits or compacts in its own way. Null follows the suite.
/// </summary>
public sealed record SetProductAccess : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>Who sees it.</summary>
    public Visibility? Visibility { get; init; }

    /// <summary>Who gets its source.</summary>
    public Source? Source { get; init; }

    /// <summary>Reports a day by someone with no role, counted by itself; -1 for no limit.</summary>
    public int? ReportLimit { get; init; }

    /// <summary>Comments a day by someone with no role, counted by itself; -1 for no limit.</summary>
    public int? CommentLimit { get; init; }

    /// <summary>Days after which a merged or cancelled change is compacted; 0 for never.</summary>
    public int? CompactDays { get; init; }
}
