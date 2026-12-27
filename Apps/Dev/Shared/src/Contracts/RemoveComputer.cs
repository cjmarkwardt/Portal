namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Signs a runner out.
/// </summary>
public sealed record RemoveComputer : IRequest<Done>
{
    /// <summary>The computer.</summary>
    public required string ComputerId { get; init; }
}
