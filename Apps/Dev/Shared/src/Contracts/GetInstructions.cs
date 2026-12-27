namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's instructions.
/// </summary>
public sealed record GetInstructions : IRequest<InstructionsView>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
