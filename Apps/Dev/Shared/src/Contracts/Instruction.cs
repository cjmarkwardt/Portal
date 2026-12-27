namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite instruction.
/// </summary>
public sealed record Instruction
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The text.</summary>
    public required string Text { get; init; }

    /// <summary>Whether new lines get it switched on.</summary>
    public bool DefaultOn { get; init; } = true;

    /// <summary>What future minor lines of a major get.</summary>
    public IReadOnlyList<MajorRule> MajorRules { get; init; } = [];

    /// <summary>Lines it is switched off on.</summary>
    public IReadOnlyList<string> OffLineIds { get; init; } = [];
}
