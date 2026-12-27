namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Switches an instruction on a line.
/// </summary>
public sealed record SwitchInstruction : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The instruction.</summary>
    public required string InstructionId { get; init; }

    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>On or off.</summary>
    public required bool On { get; init; }
}
