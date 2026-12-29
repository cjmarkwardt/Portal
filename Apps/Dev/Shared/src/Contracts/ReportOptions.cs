namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What may be settled while reporting on a product.
/// </summary>
public sealed record ReportOptions
{
    /// <summary>Whether AI work may be run, which choosing an engine, starting and auto complete need.</summary>
    public bool CanRun { get; init; } = false;

    /// <summary>Whether auto merge may be turned on.</summary>
    public bool CanMerge { get; init; } = false;

    /// <summary>Whether it may be set to depend on other changes.</summary>
    public bool CanDepend { get; init; } = false;

    /// <summary>The engines the one asking may use.</summary>
    public IReadOnlyList<EngineChoice> Engines { get; init; } = [];

    /// <summary>The engine used when none is chosen, if the one asking may use it.</summary>
    public string? DefaultEngineId { get; init; }

    /// <summary>The labels that may be set.</summary>
    public IReadOnlyList<Label> Labels { get; init; } = [];
}
