namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Removes an instruction.
/// </summary>
public sealed record RemoveInstruction : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The instruction.</summary>
    public required string InstructionId { get; init; }
}
