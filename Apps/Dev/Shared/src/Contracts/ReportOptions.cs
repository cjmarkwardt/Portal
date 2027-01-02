namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What may be settled while reporting on a product.
/// </summary>
public sealed record ReportOptions
{
    /// <summary>Whether AI work may be run, which choosing an engine, starting and auto complete need.</summary>
    public bool CanRun { get; init; } = false;

    /// <summary>Whether the text may be dictated, as developers of the product may.</summary>
    public bool CanDictate { get; init; } = false;

    /// <summary>Whether auto merge may be turned on.</summary>
    public bool CanMerge { get; init; } = false;

    /// <summary>Whether a change open for work may be added, rather than a report sent.</summary>
    public bool CanAdd { get; init; } = false;

    /// <summary>Whether it may be set to depend on other changes.</summary>
    public bool CanDepend { get; init; } = false;

    /// <summary>The labels that may be set.</summary>
    public IReadOnlyList<Label> Labels { get; init; } = [];

    /// <summary>The agents the reporter may choose.</summary>
    public IReadOnlyList<AgentChoice> Agents { get; init; } = [];

    /// <summary>What would be used without a choice.</summary>
    public string? DefaultAgentId { get; init; }
}
