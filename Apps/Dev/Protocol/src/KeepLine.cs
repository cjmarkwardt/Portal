namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Tells a runner's worker what a line has, once it has that state, so that what is made from merged files is told from
/// what is not.
/// </summary>
public sealed record KeepLine : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The commit it has.</summary>
    public required string Commit { get; init; }
}
