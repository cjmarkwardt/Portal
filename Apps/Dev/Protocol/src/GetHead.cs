namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// The commit a line is at.
/// </summary>
public sealed record GetHead : IRequest<TextResult>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The line.</summary>
    public required string LineId { get; init; }
}
