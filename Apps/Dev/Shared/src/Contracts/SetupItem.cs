namespace Markwardt.Portal.Dev.Shared;

/// <summary>Something still missing for AI work.</summary>
public sealed record SetupItem
{
    /// <summary>What is missing.</summary>
    public required string Text { get; init; }

    /// <summary>Where it is done, relative to Dev.</summary>
    public string? Address { get; init; }

    /// <summary>Whether this step is already done.</summary>
    public bool IsDone { get; init; } = false;
}
