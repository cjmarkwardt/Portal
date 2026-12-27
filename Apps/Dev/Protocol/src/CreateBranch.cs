namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Makes a line from another.
/// </summary>
public sealed record CreateBranch : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The new line.</summary>
    public required string LineId { get; init; }

    /// <summary>The line it starts from.</summary>
    public required string FromLineId { get; init; }
}
