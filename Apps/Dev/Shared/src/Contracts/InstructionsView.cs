namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's instructions.
/// </summary>
public sealed record InstructionsView
{
    /// <summary>The instructions.</summary>
    public IReadOnlyList<Instruction> Items { get; init; } = [];

    /// <summary>The lines.</summary>
    public IReadOnlyList<InstructionLine> Lines { get; init; } = [];

    /// <summary>Whether the viewer may edit items.</summary>
    public bool CanEdit { get; init; } = false;
}
