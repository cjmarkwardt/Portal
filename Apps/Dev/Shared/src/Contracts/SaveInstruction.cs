namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets the instructions of one kind of work.
/// </summary>
public sealed record SaveInstruction : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product whose own instructions they are, else the suite's.</summary>
    public string? ProductId { get; init; }

    /// <summary>The kind of work.</summary>
    public required InstructionKind Kind { get; init; }

    /// <summary>The text, empty for none.</summary>
    public required string Text { get; init; }
}
