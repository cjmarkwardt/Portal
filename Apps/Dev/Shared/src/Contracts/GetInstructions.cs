namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The instructions of a suite, or those a product adds to them.
/// </summary>
public sealed record GetInstructions : IRequest<InstructionsView>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product whose own instructions are wanted, else the suite's.</summary>
    public string? ProductId { get; init; }
}
