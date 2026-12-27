namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds or edits an instruction.
/// </summary>
public sealed record SaveInstruction : IRequest<IdResult>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The instruction, or null for a new one.</summary>
    public string? InstructionId { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The text.</summary>
    public required string Text { get; init; }

    /// <summary>Whether new lines get it.</summary>
    public required bool DefaultOn { get; init; }

    /// <summary>Rules for future minor lines.</summary>
    public IReadOnlyList<MajorRule> MajorRules { get; init; } = [];
}
