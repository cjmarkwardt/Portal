namespace Markwardt.Portal.Dev.Shared;

/// <summary>What a helper of a job used of the engine it runs on, since that was last said.</summary>
public sealed record HelperUse
{
    /// <summary>The helper's name in the job, by which Dev knows the engine it handed out for it.</summary>
    public required string Name { get; init; }

    /// <summary>The tokens used.</summary>
    public long Tokens { get; init; }

    /// <summary>The windows its provider reported, or none when nothing new is known.</summary>
    public IReadOnlyList<UsageWindow> Windows { get; init; } = [];

    /// <summary>Whether its provider refused it at a usage limit.</summary>
    public bool IsLimit { get; init; } = false;

    /// <summary>When the provider says there is room again, after a usage limit.</summary>
    public DateTimeOffset? ResetsAt { get; init; }

    /// <summary>Whether it failed for want of a sign-in or a tool that can be used.</summary>
    public bool IsUnavailable { get; init; } = false;
}
